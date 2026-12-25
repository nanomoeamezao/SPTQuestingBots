using Comfort.Common;
using EFT;
using EFT.GameTriggers;
using HarmonyLib;
using QuestingBots.Components;
using QuestingBots.Helpers;
using QuestingBots.Utils;
using SPTushonka.Reflection.Patching;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;

namespace QuestingBots.Patches
{
    public class TriggerZoneBotPoliticPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(TriggerZone), nameof(TriggerZone.IgnorePlayerByBotPolitic), new[] { typeof(Player) });
        }

        [PatchPostfix]
        protected static void PatchPostfix(TriggerZone __instance, Player player, ref bool __result)
        {
            if (__result && player.IsAI && __instance._botPolitic == TriggerZone.EBotPolitic.Ignore && !ShouldIgnorePlayer(player, __instance))
            {
                __result = false;
            }
        }

        private static bool ShouldIgnorePlayer(Player player, TriggerZone zone)
        {
            if (!player.IsAI)
            {
                return false;
            }

            BotOwner botOwner = player.GetBotOwner();
            if (botOwner == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Could not get BotOwner for " + player.GetText());
                return false;
            }

            // EFT behavior should only be changed for alarm TriggerZones
            LocationData? locationData = Singleton<GameWorld>.Instance?.GetComponent<LocationData>();
            if (locationData == null || !locationData.IsTriggerZoneForAlarm(zone))
            {
                return true;
            }

            if (botOwner.WillBeAPMC() || botOwner.WillBeAPlayerScav())
            {
                return false;
            }

            return true;
        }
    }
}
