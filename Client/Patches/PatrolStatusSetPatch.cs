using EFT;
using QuestingBots.Helpers;
using SPTushonka.Reflection.Patching;
using System;
using System.Reflection;

namespace QuestingBots.Patches
{
    public class PatrolStatusSetPatch : ModulePatch
    {
        [ThreadStatic]
        internal static IntPtr ProtectedOwner;

        protected override MethodBase GetTargetMethod() => typeof(PatrollingData).GetProperty(nameof(PatrollingData.Status))!.SetMethod!;

        [PatchPrefix]
        protected static void PatchPrefix(PatrollingData __instance, out IntPtr __state)
        {
            __state = ProtectedOwner;
            var bot = __instance._owner;
            ProtectedOwner = bot != null && bot.Brain != null &&
                (bot.IsUsingQuestingBotsBrainLayer() || (bot.GetActiveLayerName() == "Looting" && bot.IsAllowedToQuest()))
                ? bot.Pointer : IntPtr.Zero;
        }

        [PatchFinalizer]
        protected static void PatchFinalizer(IntPtr __state) => ProtectedOwner = __state;
    }

    public class PatrolStopMovePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => typeof(BotOwner).GetMethod(nameof(BotOwner.StopMove), Type.EmptyTypes)!;

        [PatchPrefix]
        protected static bool PatchPrefix(BotOwner __instance) => PatrolStatusSetPatch.ProtectedOwner != __instance.Pointer;
    }
}
