using System;
using System.Reflection;
using EFT;
using EFT.AssetsManager;
using QuestingBots.Controllers;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace QuestingBots.Patches
{
    internal class ReturnToPoolPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(AssetPoolObject).GetMethod(nameof(AssetPoolObject.ReturnToPool), new Type[] { typeof(GameObject), typeof(bool) })!;
        }

        [PatchPrefix]
        protected static void PatchPrefix(GameObject gameObject)
        {
            foreach (var botOwner in gameObject.GetComponentsInChildren<BotOwner>(true))
            {
                botOwner.RemoveObjectiveManager();
            }
        }
    }
}
