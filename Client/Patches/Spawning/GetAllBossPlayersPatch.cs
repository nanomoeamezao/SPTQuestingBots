using System;
using Il2CppSystem.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using EFT;
using SPTushonka.Reflection.Patching;

namespace QuestingBots.Patches.Spawning
{
    public class GetAllBossPlayersPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(BotSpawner).GetMethod(nameof(BotSpawner.GetAllBossPLayers), BindingFlags.Public | BindingFlags.Instance);
        }

        [PatchPrefix]
        protected static bool PatchPrefix(BotSpawner __instance, ref List<Player> __result)
        {
            List<Player> humanBossPlayers = new List<Player>();
            foreach (Player player in __instance._allPlayers)
            {
                if (player == null || player.IsAI)
                {
                    continue;
                }

                if (!player.AIData.IAmBoss)
                {
                    continue;
                }

                humanBossPlayers.Add(player);
            }

            __result = humanBossPlayers;
            return false;
        }
    }
}
