using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using SPTushonka.Reflection.Patching;
using EFT;
using QuestingBots.Helpers;

namespace QuestingBots.Patches.Spawning.Advanced
{
    public class BotDiedPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(BotSpawner).GetMethod(nameof(BotSpawner.BotDied), BindingFlags.Public | BindingFlags.Instance);
        }

        [PatchPrefix]
        protected static bool PatchPrefix(BotSpawner __instance, BotOwner bot)
        {
            if (!bot.ShouldPlayerBeTreatedAsHuman())
            {
                return true;
            }

            bot.IsDead = true;

            if (__instance._bots.Remove(bot))
                __instance.OnBotRemovedField?.Invoke(bot);

            return false;
        }
    }
}
