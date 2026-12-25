using BepInEx;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using Comfort.Common;
using HarmonyLib;
using QuestingBots.Components.Spawning;
using QuestingBots.Helpers;
using QuestingBots.Utils;
using QuestingBots.Utils.Benchmarking;
using SPTushonka.Reflection.Patching;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QuestingBots
{
    [BepInIncompatibility("com.pandahhcorp.aidisabler")]
    [BepInIncompatibility("com.dvize.AILimit")]
    [BepInIncompatibility("com.janky.phobos")]
    [BepInIncompatibility("com.chazut.orbit")]
    [BepInDependency("xyz.drakia.waypoints", "1.9.0")]
    [BepInDependency("xyz.drakia.bigbrain", "2.0.0")]
    [BepInPlugin(ModInfo.GUID, ModInfo.MODNAME, ModInfo.MOD_VERSION)]
    [BepInDependency("com.sptushonka.core", "5.0.0")]
    public class QuestingBotsPlugin : BasePlugin
    {
        private static QuestingBotsPlugin? instance;
        private readonly List<ModulePatch> gameHooks = new();
        private bool stockWavesAvailable;

        public override void Load()
        {
            instance = this;
            ManagedSingleton<LoggingUtil>.Create(new LoggingUtil(Log));
            ManagedSingleton<ConfigUtil>.Create(new ConfigUtil());

            new Patches.RaidStartupGuardPatch().Enable();


            try
            {
                var config = ManagedSingleton<ConfigUtil>.Instance.CurrentConfig
                    ?? throw new InvalidOperationException("Could not retrieve Questing Bots configuration from the matching server");
                stockWavesAvailable = !config.Enabled || !config.BotSpawns.Enabled;
                if (config.Enabled)
                {
                    if (config.Questing.Enabled)
                    {
                        _ = ManagedSingleton<ConfigUtil>.Instance.MinimumSurvivalSeconds;
                    }
                    ManagedSingleton<EftAccessToolsUtil>.Create(new EftAccessToolsUtil());
                    RegisterComponents();
                    EnableMod();
                    Enable(new Patches.MenuShowPatch());
                }
                else
                {
                    Patches.RaidStartupGuardPatch.AllowRaid();
                }
            }
            catch (Exception exception)
            {
                string message = Patches.RaidStartupGuardPatch.ReportStartupFailure(exception, stockWavesAvailable);
                HandleStartupFailure(message);
            }
        }

        internal static void FinishGameInitialization(Action initialize)
        {
            if (instance == null)
            {
                return;
            }

            string? failure = Patches.RaidStartupGuardPatch.FinishInitialization(initialize, instance.stockWavesAvailable);
            if (failure != null)
            {
                instance.HandleStartupFailure(failure);
                return;
            }

            instance.Log.LogInfo("Questing Bots startup complete");
        }

        private void HandleStartupFailure(string message)
        {
            IL2CPPChainloader.Instance?.DependencyErrors.Add(message);
            Log.LogError(message);

            for (int i = gameHooks.Count - 1; i >= 0; i--)
            {
                try
                {
                    if (gameHooks[i].TargetMethod != null)
                    {
                        gameHooks[i].Disable();
                    }
                }
                catch (Exception exception)
                {
                    Log.LogError(exception);
                }
            }
        }

        private void Enable(ModulePatch patch)
        {
            gameHooks.Add(patch);
            patch.Enable();
        }

        private static void RegisterComponents()
        {
            ClassInjector.RegisterTypeInIl2Cpp<Components.QuestValidationComponent>();
            ClassInjector.RegisterTypeInIl2Cpp<Components.LocationData>();
            ClassInjector.RegisterTypeInIl2Cpp<Components.DebugData>();
            ClassInjector.RegisterTypeInIl2Cpp<Components.PathRenderer>();
            ClassInjector.RegisterTypeInIl2Cpp<Components.PlayerData>();
            ClassInjector.RegisterTypeInIl2Cpp<Components.LightkeeperIslandMonitor>();
            ClassInjector.RegisterTypeInIl2Cpp<Components.BotQuestBuilder>();
            ClassInjector.RegisterTypeInIl2Cpp<Components.BotIdentityData>();
            ClassInjector.RegisterTypeInIl2Cpp<Components.BotObjectiveManager>();
            ClassInjector.RegisterTypeInIl2Cpp<Components.BotQuestSelector>();
            ClassInjector.RegisterTypeInIl2Cpp<BotLogic.LogicLayerMonitor>();
            ClassInjector.RegisterTypeInIl2Cpp<BotLogic.HiveMind.BotHiveMindMonitor>();
            ClassInjector.RegisterTypeInIl2Cpp<BotLogic.BotMonitor.BotMonitorController>();
            ClassInjector.RegisterTypeInIl2Cpp<BotGenerationManager>();
            ClassInjector.RegisterTypeInIl2Cpp<PMCGenerator>();
            ClassInjector.RegisterTypeInIl2Cpp<PScavGenerator>();
        }

        private void EnableMod()
        {
            if (!QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.IsModEnabled())
            {
                return;
            }

            QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Loading QuestingBots...enabling patches...");

            EnableCommonPatches();
            EnableLocalAvoidancePatches();
            EnableLighthousePatches();
            EnableLabyrinthPatches();

            EnableBotSpawningPatches();
            EnablePlayerScavGenerationPatches();
            RegisterBotGenerators();

            EnableDebugPatches();

            // Add options to the F12 menu
            QuestingBotsPluginConfig.BuildConfigOptions(Config);
        }

        private void EnableCommonPatches()
        {
            Enable(new Patches.TarkovInitPatch());
            Enable(new Patches.BotsControllerInitPatch());
            Enable(new Patches.BotsControllerStopPatch());
            Enable(new Patches.BotOwnerBrainActivatePatch());
            Enable(new Patches.IsFollowerSuitableForBossPatch());
            Enable(new Patches.OnBeenKilledByAggressorPatch());
            Enable(new Patches.AirdropLandPatch());
            Enable(new Patches.ServerRequestPatch());
            Enable(new Patches.CheckLookEnemyPatch());
            Enable(new Patches.ReturnToPoolPatch());
            Enable(new Patches.BotOwnerDisposePatch());
            Enable(new Patches.ProcessSourceOcclusionPatch());
            Enable(new Patches.BotOwnerSprintPatch());
            Enable(new Patches.ExfiltrationOnItemTransferredPatch());
            Enable(new Patches.PatrolStatusSetPatch());
            Enable(new Patches.PatrolStopMovePatch());
        }

        private void EnableLocalAvoidancePatches()
        {
            Enable(new Patches.LocalAvoidance.OverrideLocalAvoidanceDistancesPatch());
            Enable(new Patches.LocalAvoidance.OverrideLocalAvoidancePowerLimitPatch());

            // This seems to cause more problems than it solves
            //new Patches.LocalAvoidance.DisableEftNavMeshCorrectionPatch().Enable();
        }

        private void EnableLighthousePatches()
        {
            Enable(new Patches.Lighthouse.MineDirectionalShouldExplodePatch());
            Enable(new Patches.Lighthouse.LighthouseTraderZoneAwakePatch());
            Enable(new Patches.Lighthouse.LighthouseTraderZonePlayerAttackPatch());
        }

        private void EnableLabyrinthPatches()
        {
            Enable(new Patches.CanDeactivateMinePatch());

            if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.LabyrinthQuests.PMCBotsTriggerAlarms)
            {
                Enable(new Patches.TriggerZoneBotPoliticPatch());
            }
        }

        private void EnableDebugPatches()
        {
            if (!QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.IsDebugEnabled())
            {
                return;
            }

#if DEBUG
            AddBenchmarkingPatches();

            //new Patches.DebugPatches.HandleFinishedTaskPatch().Enable();
            //new Patches.DebugPatches.HandleFinishedTaskPatch2().Enable();
            Enable(new Patches.DebugPatches.OnItemTakenPatch());
            Enable(new Patches.DebugPatches.TeleportDebuggingPatch());
            Enable(new Patches.DebugPatches.SetPlayerToNavMeshDebuggingPatch());
#endif
        }

        private void AddBenchmarkingPatches()
        {
            Harmony harmony = new Harmony(ModInfo.GUID + "debug");
            harmony.PatchAll(typeof(BenchmarkingPatchGenerator));
        }

        private void EnableBotSpawningPatches()
        {
            if (!QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.Enabled)
            {
                return;
            }

            QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Loading QuestingBots...enabling patches...enabling spawning patches");

            Enable(new Patches.Spawning.GameStartPatch());
            Enable(new Patches.Spawning.TimeHasComeScreenClassChangeStatusPatch());
            Enable(new Patches.Spawning.ActivateBossesByWavePatch());
            Enable(new Patches.Spawning.AddEnemyPatch());
            Enable(new Patches.Spawning.TryLoadBotsProfilesOnStartPatch());
            Enable(new Patches.Spawning.SetNewBossPatch());
            Enable(new Patches.Spawning.GetAllBossPlayersPatch());
            Enable(new Patches.Spawning.ActivateBotsByWavePatch());

            Enable(new Patches.Spawning.Advanced.GetListByZonePatch());
            Enable(new Patches.Spawning.Advanced.ExceptAIPatch());
            Enable(new Patches.Spawning.Advanced.BotDiedPatch());
            Enable(new Patches.Spawning.Advanced.TryToSpawnInZoneAndDelayPatch());

            Enable(new Patches.Spawning.ScavLimits.SpawnPointIsValidPatch());
            Enable(new Patches.Spawning.ScavLimits.TrySpawnFreeAndDelayPatch());
            Enable(new Patches.Spawning.ScavLimits.NonWavesSpawnScenarioCreatePatch());
            Enable(new Patches.Spawning.ScavLimits.BotsControllerStopPatch());

            if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.SpawnInitialBossesFirst)
            {
                Enable(new Patches.Spawning.InitBossSpawnLocationPatch());
            }

            if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.PMCHostilityAdjustments.Enabled && QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.PMCHostilityAdjustments.PMCsAlwaysHostileAgainstPMCs)
            {
                Enable(new Patches.Spawning.BotsGroupIsPlayerEnemyPatch());
            }
        }

        private void RegisterBotGenerators()
        {
            if (!QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.Enabled)
            {
                return;
            }

            if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.PMCs.Enabled)
            {
                BotGenerator.RegisterBotGenerator<Components.Spawning.PMCGenerator>();
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Enabled PMC bot generation");
            }
            if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.PScavs.Enabled)
            {
                BotGenerator.RegisterBotGenerator<Components.Spawning.PScavGenerator>(true);
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Enabled PScav bot generation");
            }
        }

        private void EnablePlayerScavGenerationPatches()
        {
            if (!ShouldEnablePlayerScavGenerationPatches())
            {
                return;
            }

            Enable(new Patches.PScavProfilePatch());
        }

        private bool ShouldEnablePlayerScavGenerationPatches()
        {
            if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.Enabled && QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.PScavs.Enabled)
            {
                return true;
            }

            if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.AdjustPScavChance.Enabled)
            {
                return true;
            }

            return false;
        }
    }
}
