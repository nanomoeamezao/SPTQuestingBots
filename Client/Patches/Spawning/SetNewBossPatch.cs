using EFT;
using QuestingBots.Helpers;
using QuestingBots.Utils;
using SPTushonka.Reflection.Patching;
using System;
using System.Collections.Generic;
using System.Reflection;

namespace QuestingBots.Patches.Spawning
{
    public class SetNewBossPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(BossGroup).GetMethod(nameof(BossGroup.RemoveBoss), BindingFlags.Public | BindingFlags.Instance);
        }

        [PatchPrefix]
        protected static void PatchPrefix(BossGroup __instance, IBotOwner boss, out List<BotOwner>? __state)
        {
            __state = null;
            if (boss == null || __instance._boss?.Pointer != boss.Pointer || __instance._members == null)
                return;

            __state = new List<BotOwner>();
            foreach (var member in __instance._members)
            {
                if (member == null || member.Pointer == boss.Pointer || member.IsDead)
                    continue;
                __state.Add(member);
                if (member.BotFollower?.BossToFollow?.Player() is { } leader && leader.Pointer == __instance._boss.GetPlayer?.Pointer)
                    member.BotFollower.BossToFollow = null;
            }
        }

        [PatchPostfix]
        protected static void PatchPostfix(BossGroup __instance, IBotOwner boss, List<BotOwner>? __state)
        {
            if (__state == null || (__instance._boss != null && __instance._boss.Pointer != boss.Pointer))
                return;
            __instance._boss = __state.Find(member => !member.IsDead && member.Boss?.IamBoss == true);
            if (__instance._boss == null && __state.Count > 1)
                ManagedSingleton<LoggingUtil>.Instance.LogWarning("Could not find a new boss to replace " + boss.TryCast<BotOwner>()?.GetText());
        }
    }
}
