using EFT;
using HarmonyLib;
using QuestingBots.Controllers;
using SPTushonka.Reflection.Patching;
using System.Reflection;

namespace QuestingBots.Patches
{
    internal sealed class BotOwnerDisposePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(BotOwner), nameof(BotOwner.Dispose), new[] { typeof(bool) });
        }

        [PatchPrefix]
        private static void PatchPrefix(BotOwner __instance)
        {
            __instance.RemoveObjectiveManager();
        }
    }
}
