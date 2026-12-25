using QuestingBots.BehaviorExtensions;
using QuestingBots.Components.Spawning;
using Comfort.Common;
using EFT;
using QuestingBots.Components;
using QuestingBots.Utils;
using SPTushonka.Reflection.Patching;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace QuestingBots.Patches
{
    public class BotsControllerInitPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(BotsController).GetMethod(nameof(BotsController.Init), BindingFlags.Public | BindingFlags.Instance);
        }

        [PatchPostfix]
        protected static void PatchPostfix()
        {
            var world = Singleton<GameWorld>.Instance;
            if (world == null)
            {
                ManagedSingleton<LoggingUtil>.Instance.LogError("Could not initialize Questing Bots without a game world");
                return;
            }

            var manager = world.gameObject.GetOrAddManagedComponent<BotGenerationManager>();
            if (manager.SchedulerInitialized)
            {
                return;
            }

            try
            {
                var location = world.gameObject.GetOrAddManagedComponent<LocationData>();
                if (!location.IsInitialized)
                {
                    throw new InvalidOperationException(location.InitializationError ?? "Questing Bots location data was not initialized");
                }

                GetOrAddCommonGameWorldComponents();
                var spawnSettings = ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns;
                if (spawnSettings.Enabled)
                {
                    BotGenerator.RunBotGenerationTasks(manager, location);
                    if (spawnSettings.DelayGameStartUntilBotGenFinishes)
                    {
                        Spawning.GameStartPatch.DelayGameStart();
                    }
                }
            }
            catch (Exception exception)
            {
                manager.FailSchedulerStartup(exception);
                ManagedSingleton<LoggingUtil>.Instance.LogError(exception.ToString());
            }
        }

        public static void GetOrAddCommonGameWorldComponents()
        {
            Singleton<GameWorld>.Instance.gameObject.GetOrAddManagedComponent<DebugData>();
            Singleton<GameWorld>.Instance.gameObject.GetOrAddManagedComponent<PathRenderer>();

            PlayerData playerData = Singleton<GameWorld>.Instance.gameObject.GetOrAddManagedComponent<PlayerData>();
            QuestingBots.Utils.ManagedSingleton<PlayerData>.Create(playerData);
        }
    }
}
