using System;
using System.Reflection;
using EFT;
using QuestingBots.Helpers;
using SPTushonka.Reflection.Patching;

namespace QuestingBots.Patches
{
    internal class PScavProfilePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(ABotProfileCreator).GetMethod(nameof(ABotProfileCreator.GetNewProfile), new[] { typeof(BotCreationData), typeof(bool) })!;
        }

        [PatchPrefix]
        protected static bool PatchPrefix(ABotProfileCreator __instance, ref Profile __result, BotCreationData data, bool withDelete)
        {
            if (!data.IsValidSpawnType(WildSpawnType.assault) && !data.IsValidSpawnType(WildSpawnType.assaultGroup))
            {
                return true;
            }

            bool shouldSpawnPScav = RaidHelpers.ShouldSpawnPScavByChance();
            var cachedProfiles = __instance._simpleProfiles;
            var matchingProfiles = new Il2CppSystem.Collections.Generic.List<Profile>();
            foreach (var profile in cachedProfiles)
            {
                if (profile.WillBeAPlayerScav() == shouldSpawnPScav)
                {
                    matchingProfiles.Add(profile);
                }
            }

            __result = matchingProfiles.Count > 0 ? data.ChooseProfile(matchingProfiles, false) : null!;
            if (__result != null && withDelete)
            {
                cachedProfiles.Remove(__result);
            }

            return false;
        }
    }
}
