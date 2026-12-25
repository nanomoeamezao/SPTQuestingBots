using Comfort.Common;
using EFT;
using QuestingBots.Components;
using QuestingBots.Components.Spawning;
using QuestingBots.Controllers;
using QuestingBots.Utils.Benchmarking;
using SPTushonka.Reflection.Patching;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace QuestingBots.Patches
{
    public class BotsControllerStopPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(BotsController).GetMethod(nameof(BotsController.StopGettingInfo), BindingFlags.Public | BindingFlags.Instance);
        }

        [PatchPostfix]
        protected static void PatchPostfix()
        {
            BotObjectiveManagerFactory.Clear();
            BotGenerator.EndRaid();
            var world = Singleton<GameWorld>.Instance;
            if (world == null)
            {
                RemoveCommonGameWorldComponents();
                BotJobAssignmentController.Clear();
                BotRegistrationManager.Clear();
                BotLogic.HiveMind.BotHiveMindMonitor.Clear();
                return;
            }

            // Stop updating debug overlays
            if (world.gameObject.TryGetComponent(out Components.DebugData debugController))
            {
                //QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Disabling " + debugController.GetType().FullName + "...");
                debugController.enabled = false;
            }

            RemoveCommonGameWorldComponents();

            // Disable all bot generators
            foreach (Components.Spawning.BotGenerator botGenerator in world.gameObject.GetComponents<BotGenerator>())
            {
                //QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Disabling " + botGenerator.GetType().FullName + "...");
                botGenerator.enabled = false;
            }

            // Write all log files
            if (world.GetComponent<Components.BotQuestBuilder>()?.HaveQuestsBeenBuilt == true)
            {
                long timestamp = DateTime.Now.ToFileTimeUtc();

                BotJobAssignmentController.WriteQuestLogFile(timestamp);
                BotJobAssignmentController.WriteBotJobAssignmentLogFile(timestamp);

#if DEBUG
                BenchmarkService.LogAllBenchmarksAndReset(timestamp);
#endif
            }

            // Erase all bot and bot-assignment tracking data
            BotJobAssignmentController.Clear();
            Controllers.BotRegistrationManager.Clear();

            // Not really needed since BotHiveMindMonitor is attached to GameWorld, but this may reduce CPU load a tad
            BotLogic.HiveMind.BotHiveMindMonitor.Clear();
        }

        public static void RemoveCommonGameWorldComponents()
        {
            if (QuestingBots.Utils.ManagedSingleton<PlayerData>.Instance != null)
            {
                QuestingBots.Utils.ManagedSingleton<PlayerData>.Release();
            }
        }
    }
}
