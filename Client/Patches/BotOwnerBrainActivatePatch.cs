using EFT;
using QuestingBots.Controllers;
using SPTushonka.Reflection.Patching;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace QuestingBots.Patches
{
    public class BotOwnerBrainActivatePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(BotOwner).GetMethod(nameof(BotOwner.Activate), Type.EmptyTypes)!;
        }

        [PatchPostfix]
        protected static void PatchPostfix(BotOwner __instance)
        {
            __instance.GetOrAddObjectiveManager();
        }
    }
}
