using EFT;
using EFT.Game.Spawning;
using QuestingBots.Helpers;
using SPTushonka.Reflection.Patching;
using System;
using Il2CppSystem.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace QuestingBots.Patches.Spawning.Advanced
{
    public class ExceptAIPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(PlayersCollectionExtension).GetMethod(nameof(PlayersCollectionExtension.ExceptAI), BindingFlags.Public | BindingFlags.Static);
        }

        [PatchPrefix]
        protected static bool PatchPrefix(ref IEnumerable<IPlayer> __result, IEnumerable<IPlayer> persons)
        {
            var filtered = new List<IPlayer>();
            foreach (var player in persons)
            {
                if (player != null && player.ShouldPlayerBeTreatedAsHuman()) filtered.Add(player);
            }
            __result = filtered.Cast<IEnumerable<IPlayer>>();

            return false;
        }
    }
}
