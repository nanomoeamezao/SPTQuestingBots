using QuestingBots.Helpers;
using QuestingBots.Patches;
using QuestingBots.Services.Internal;
using QuestingBots.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace QuestingBots.Services.Spawning
{
    [Injectable(TypePriority = OnLoadOrder.Preload + QuestingBots_Server.LOAD_ORDER_OFFSET + 1)]
    public class InitSpawningSystemService(
        LoggingUtil logger,
        ConfigUtil config,
        BotConfig botConfig,
        LocationConfig locationConfig,
        LocationTable locationTable,
        IEnumerable<IRuntimePatch> patches
    ) : AbstractService(logger, config)
    {
        private bool _initialized;

        protected override void OnLoadIfModIsEnabled()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
            var spawning = Config.CurrentConfig.BotSpawns;
            if (Config.CurrentConfig.AdjustPScavChance.Enabled || (spawning.Enabled && spawning.PScavs.Enabled))
            {
                if (!EnablePlayerScavGeneration())
                {
                    Config.CurrentConfig.AdjustPScavChance.Enabled = false;
                    spawning.PScavs.Enabled = false;
                }
            }

            if (!spawning.Enabled || (!spawning.PMCs.Enabled && !spawning.PScavs.Enabled))
            {
                return;
            }

            if ((OwnsPmcSpawns("lighthouse") || OwnsPlayerScavSpawns("lighthouse")) &&
                spawning.LimitInitialBossSpawns.DisableRogueDelay &&
                locationConfig.RogueLighthouseSpawnTimeSettings.WaitTimeSeconds > -1)
            {
                locationConfig.RogueLighthouseSpawnTimeSettings.WaitTimeSeconds = -1;
                Logger.Info("Removed SPT Rogue spawn delay on Lighthouse", true);
            }

            foreach (Location location in locationTable.GetDictionary().Values)
            {
                if (location?.Base?.Id is not string id)
                {
                    continue;
                }

                if (OwnsPmcSpawns(id))
                {
                    location.Base.BossLocationSpawn?.RemoveAll(wave => IsPmc(wave.BossName));
                    location.Base.Waves?.RemoveAll(wave => DatabaseHelpers.PMCRoles.Contains(wave.WildSpawnType));
                }

                if (OwnsPmcSpawns(id) || OwnsPlayerScavSpawns(id))
                {
                    AdjustBotCap(id.ToLowerInvariant(), location.Base.BotMax);
                }
            }

            RemoveCustomPmcWaves(locationConfig.CustomWaves?.Boss, wave => IsPmc(wave.BossName));
            RemoveCustomPmcWaves(locationConfig.CustomWaves?.Normal, wave => DatabaseHelpers.PMCRoles.Contains(wave.WildSpawnType));
            if (locationConfig.RolledBossWaves != null)
            {
                foreach (var (map, waveGroups) in locationConfig.RolledBossWaves)
                {
                    if (OwnsPmcSpawns(map))
                    {
                        foreach (var waveGroup in waveGroups)
                        {
                            waveGroup.RemoveAll(wave => IsPmc(wave.BossName));
                        }
                    }
                }
            }
        }

        private bool EnablePlayerScavGeneration()
        {
            try
            {
                _ = GenerateBotWavePatch.SetRandomisedGameVersionAndCategoryMethod;
                if (patches.TryEnablePatch<GenerateBotWavePatch>())
                {
                    botConfig.ChanceAssaultScavHasPlayerScavName = 0;
                    Logger.Info("Player scav conversion will be managed by Questing Bots");
                    return true;
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"Could not enable the Questing Bots player Scav patch: {ex.Message}");
                return false;
            }

            Logger.Error("Questing Bots player Scav patch is unavailable. Keeping stock player Scav conversion.");
            return false;
        }

        private bool OwnsPmcSpawns(string map) =>
            Config.CurrentConfig.BotSpawns.PMCs.Enabled &&
            !Config.CurrentConfig.BotSpawns.PMCs.DisabledMaps.Contains(map, StringComparer.OrdinalIgnoreCase);

        private bool OwnsPlayerScavSpawns(string map) =>
            Config.CurrentConfig.BotSpawns.PScavs.Enabled &&
            !Config.CurrentConfig.BotSpawns.PScavs.DisabledMaps.Contains(map, StringComparer.OrdinalIgnoreCase);

        private static bool IsPmc(string? role) => DatabaseHelpers.PMCRoleNames.Contains(role, StringComparer.OrdinalIgnoreCase);

        private void RemoveCustomPmcWaves<T>(Dictionary<string, List<T>>? wavesByMap, Predicate<T> isPmc)
        {
            if (wavesByMap == null)
            {
                return;
            }

            foreach (var (map, waves) in wavesByMap)
            {
                if (OwnsPmcSpawns(map))
                {
                    waves.RemoveAll(isPmc);
                }
            }
        }

        private void AdjustBotCap(string map, int eftCap)
        {
            if (!botConfig.MaxBotCap.TryGetValue(map, out int originalCap))
            {
                return;
            }

            var adjustments = Config.CurrentConfig.BotSpawns.BotCapAdjustments;
            int cap = originalCap;
            if (adjustments.UseEFTBotCaps && (!adjustments.OnlyDecreaseBotCaps || originalCap > eftCap))
            {
                cap = eftCap;
            }

            cap += adjustments.MapSpecificAdjustments.GetValueOrDefault(map);
            botConfig.MaxBotCap[map] = cap;
            if (cap != originalCap)
            {
                Logger.Info($"Updated bot cap for {map} to {cap} (original SPT cap: {originalCap}, EFT cap: {eftCap})", true);
            }
        }
    }
}
