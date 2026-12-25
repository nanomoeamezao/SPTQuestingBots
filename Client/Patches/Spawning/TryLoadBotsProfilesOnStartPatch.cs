using EFT;
using SPTushonka.Reflection.Patching;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppSystem.Threading.Tasks;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace QuestingBots.Patches.Spawning
{
    public class TryLoadBotsProfilesOnStartPatch : ModulePatch
    {
        public static List<Task<Il2CppReferenceArray<Profile>>> GenerateBotsTasks { get; private set; } = new List<Task<Il2CppReferenceArray<Profile>>>();

        public static int RemainingBotGenerationTasks => GenerateBotsTasks.Count(t => !t.IsCompleted);

        protected override MethodBase GetTargetMethod()
        {
            return typeof(BotProfileClient).GetMethod(nameof(BotProfileClient.LoadProfiles), BindingFlags.Public | BindingFlags.Instance);
        }

        [PatchPostfix]
        protected static void PatchPostfix(Task<Il2CppReferenceArray<Profile>> __result, Il2CppSystem.Collections.Generic.List<CountTypeBotWave> waves, EProfilesAskingStat stat)
        {
            GenerateBotsTasks.Add(__result);
        }
    }
}
