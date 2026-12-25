using Comfort.Common;
using EFT;
using QuestingBots.Configuration;
using QuestingBots.Helpers;
using QuestingBots.Utils;
using SPTushonka.Reflection.Patching;
using System.Reflection;
using UnityEngine;

namespace QuestingBots.Patches.LocalAvoidance
{
    public class OverrideLocalAvoidanceDistancesPatch : ModulePatch
    {
        internal static EftLocalAvoidanceConfig Settings => QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotPathing.EFTLocalAvoidance;

        protected override MethodBase GetTargetMethod() => typeof(BotLocalAvoidance).GetMethod(nameof(BotLocalAvoidance.ManualUpdate))!;

        [PatchPrefix]
        protected static bool PatchPrefix(BotLocalAvoidance __instance)
        {
            var owner = __instance._owner;
            if (owner == null || owner.Brain == null || !owner.IsAllowedToQuest())
                return true;
            if (!Settings.AllowForQuestingBots)
                return false;
            if (owner.BotsGroup == null || !owner.IsUsingQuestingBotsBrainLayer())
                return true;

            owner.GetNearestGroupMember(out float distance);
            var radius = Settings.AvoidanceRadius;
            if (distance <= radius.Max)
                return true;

            if (__instance.NotLinkedOffset != Vector3.zero)
            {
                if (distance > radius.Max * Settings.RadiusMultiplierToDropOffset)
                    __instance.DropOffset();
                else
                    __instance.OffsetDecrease();
            }
            return false;
        }
    }
}
