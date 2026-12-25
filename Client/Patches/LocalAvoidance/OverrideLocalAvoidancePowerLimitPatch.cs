using EFT;
using QuestingBots.Helpers;
using SPTushonka.Reflection.Patching;
using System.Reflection;
using UnityEngine;

namespace QuestingBots.Patches.LocalAvoidance
{
    public class OverrideLocalAvoidancePowerLimitPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => typeof(BotLocalAvoidance).GetMethod(nameof(BotLocalAvoidance.AddPower))!;

        [PatchPrefix]
        protected static void PatchPrefix(BotLocalAvoidance __instance, ref Vector3 __0, out bool __state)
        {
            var bot = __instance._owner;
            var settings = OverrideLocalAvoidanceDistancesPatch.Settings;
            __state = settings.AllowForQuestingBots && bot != null && bot.Brain != null && bot.BotsGroup != null &&
                bot.IsAllowedToQuest() && bot.IsUsingQuestingBotsBrainLayer();
            if (!__state)
                return;

            bot!.GetNearestGroupMember(out float distance);
            var radius = settings.AvoidanceRadius;
            if (distance > radius.Min)
                __0 *= Mathf.InverseLerp((float)radius.Max, (float)radius.Min, distance);
        }

        [PatchPostfix]
        protected static void PatchPostfix(BotLocalAvoidance __instance, bool __state)
        {
            if (!__state)
                return;

            var limit = OverrideLocalAvoidanceDistancesPatch.Settings.RepulsionPowerLimit;
            __instance._notLinkedOffset = Vector3.ClampMagnitude(__instance.NotLinkedOffset, limit);
            __instance._totalOffset = Vector3.ClampMagnitude(__instance.TotalOffset, limit);
        }
    }
}
