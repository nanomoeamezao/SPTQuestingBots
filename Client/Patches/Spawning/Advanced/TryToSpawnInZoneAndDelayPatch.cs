using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using SPTushonka.Reflection.Patching;
using EFT;
using EFT.Game.Spawning;
using Comfort.Common;
using QuestingBots.Utils;

namespace QuestingBots.Patches.Spawning.Advanced
{
    public class TryToSpawnInZoneAndDelayPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(BotSpawner).GetMethod(nameof(BotSpawner.TryToSpawnInZoneAndDelay), BindingFlags.Public | BindingFlags.Instance);
        }

        [PatchPostfix]
        protected static void PatchPostfix(BotCreationData data)
        {
            if (!QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
            {
                return;
            }

            IEnumerable<string> botData = data.Profiles.Select(p => "[" + p.Info.Settings.Role.ToString() + " " + p.GetCorrectedNickname() + "]");
            QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Trying to spawn wave with: " + string.Join(", ", botData) + "...");
        }
    }
}
