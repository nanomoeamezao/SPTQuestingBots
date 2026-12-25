using Comfort.Common;
using EFT;
using Il2CppSystem.Threading.Tasks;
using QuestingBots.BehaviorExtensions;
using QuestingBots.Helpers;
using QuestingBots.Utils;
using SPTushonka.Reflection.Patching;
using System;
using System.Collections;
using System.Reflection;

namespace QuestingBots.Patches.Spawning
{
    public class ActivateBotsByWavePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(BotsController).GetMethod(nameof(BotsController.ActivateBotsByWave), new[] { typeof(SpawnWave) })!;
        }

        [PatchPrefix]
        protected static bool PatchPrefix(BotsController __instance, ref Task __result, SpawnWave wave)
        {
            if (!RaidHelpers.ForcePScavs || wave.WildSpawnType is not (WildSpawnType.assault or WildSpawnType.assaultGroup))
            {
                return true;
            }

            GameWorld world = Singleton<GameWorld>.Instance;
            if (world == null)
            {
                return true;
            }

            var completion = new TaskCompletionSource<Il2CppSystem.Object>();
            __result = completion.Task;
            world.StartManagedCoroutine(DelayUntilPScavsGenerated(__instance, wave, completion));
            return false;
        }

        private static IEnumerator DelayUntilPScavsGenerated(BotsController controller, SpawnWave wave, TaskCompletionSource<Il2CppSystem.Object> completion)
        {
            ManagedSingleton<LoggingUtil>.Instance.LogDebug("Waiting for player Scav profiles before spawning an EFT Scav wave");
            while (RaidHelpers.ForcePScavs)
            {
                yield return null;
            }

            Task task;
            try
            {
                task = controller.ActivateBotsByWave(wave);
            }
            catch (Exception exception)
            {
                completion.TrySetException(new Il2CppSystem.InvalidOperationException(exception.Message));
                yield break;
            }

            while (!task.IsCompleted)
            {
                yield return null;
            }

            if (task.IsFaulted)
            {
                completion.TrySetException(task.Exception);
            }
            else if (task.IsCanceled)
            {
                completion.TrySetCanceled();
            }
            else
            {
                completion.TrySetResult(null);
            }
        }
    }
}
