using BepInEx.Bootstrap;

using EFT;

using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace QuestingBots.ExternalMods.Interop
{
    internal static class LootingBotsInterop
    {
        private static bool _LootingBotsLoadedChecked = false;
        private static bool _LootingBotsInteropInited = false;

        private static bool _IsLootingBotsLoaded;
        private static Type? _LootingBotsExternalType;
        private static MethodInfo? _ForceBotToScanLootMethod;
        private static MethodInfo? _PreventBotFromLootingMethod;

        /**
         * Return true if Looting Bots is loaded in the client
         */
        public static bool IsLootingBotsLoaded()
        {
            // Only check for SAIN once
            if (!_LootingBotsLoadedChecked)
            {
                _LootingBotsLoadedChecked = true;
                _IsLootingBotsLoaded = BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.ContainsKey("me.skwizzy.lootingbots");
            }

            return _IsLootingBotsLoaded;
        }

        /**
         * Initialize the Looting Bots interop class data, return true on success
         */
        public static bool Init()
        {
            if (!IsLootingBotsLoaded()) return false;

            // Only check for the External class once
            if (!_LootingBotsInteropInited)
            {
                _LootingBotsInteropInited = true;

                _LootingBotsExternalType = Type.GetType("LootingBots.External, Skwizzy.LootingBots");

                // Only try to get the methods if we have the type
                if (_LootingBotsExternalType != null)
                {
                    _ForceBotToScanLootMethod = AccessTools.Method(_LootingBotsExternalType, "ForceBotToScanLoot", [typeof(BotOwner)]);
                    _PreventBotFromLootingMethod = AccessTools.Method(_LootingBotsExternalType, "PreventBotFromLooting", [typeof(BotOwner), typeof(float)]);
                }
            }

            return _ForceBotToScanLootMethod is { IsPublic: true, IsStatic: true, ReturnType: var scanReturn } && scanReturn == typeof(bool)
                && _PreventBotFromLootingMethod is { IsPublic: true, IsStatic: true, ReturnType: var suppressReturn } && suppressReturn == typeof(bool);
        }

        /**
         * Force a bot to search for loot immediately if Looting Bots is loaded. Return true if successful.
         */
        public static bool TryForceBotToScanLoot(BotOwner botOwner)
        {
            if (!Init()) return false;
            if (_ForceBotToScanLootMethod == null) return false;

            return _ForceBotToScanLootMethod.Invoke(null, [botOwner]) is true;
        }

        /**
         * Prevent a bot from searching for loot (until the scan timer expires) if Looting Bots is loaded. Return true if successful.
         */
        public static bool TryPreventBotFromLooting(BotOwner botOwner, float duration)
        {
            if (!Init()) return false;
            if (_PreventBotFromLootingMethod == null) return false;

            return _PreventBotFromLootingMethod.Invoke(null, [botOwner, duration]) is true;
        }
    }
}
