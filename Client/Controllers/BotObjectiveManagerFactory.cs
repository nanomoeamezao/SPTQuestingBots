using System.Collections.Generic;
using Comfort.Common;
using EFT;
using QuestingBots.Components;
using UnityEngine;

namespace QuestingBots.Controllers
{
    public static class BotObjectiveManagerFactory
    {
        private static readonly Dictionary<BotOwner, BotObjectiveManager> botObjectiveManagers = new();

        public static void Clear()
        {
            foreach (var owner in new List<BotOwner>(botObjectiveManagers.Keys))
            {
                owner.RemoveObjectiveManager();
            }
        }

        public static BotObjectiveManager? GetObjectiveManager(this BotOwner botOwner)
        {
            return botObjectiveManagers.TryGetValue(botOwner, out var manager) && manager != null ? manager : null;
        }

        public static BotObjectiveManager GetOrAddObjectiveManager(this BotOwner botOwner)
        {
            var manager = botOwner.GetObjectiveManager();
            if (manager != null)
            {
                return manager;
            }

            manager = botOwner.GetPlayer.gameObject.AddComponent<BotObjectiveManager>();
            botObjectiveManagers[botOwner] = manager;
            manager.Init(botOwner);
            return manager;
        }

        internal static void RemoveObjectiveManager(this BotOwner botOwner)
        {
            if (!botObjectiveManagers.Remove(botOwner, out var manager)) return;
            BotLogic.HiveMind.BotHiveMindMonitor.UnregisterBot(botOwner);
            if (manager != null)
            {
                manager.Retire();
                Object.Destroy(manager);
            }

            var world = Singleton<GameWorld>.Instance;
            var debugData = world != null ? world.GetComponent<DebugData>() : null;
            if (debugData != null) debugData.UnregisterLocalBot(botOwner);
        }

        internal static void DestroyBotComponent(MonoBehaviour? component)
        {
            if (component != null)
            {
                component.enabled = false;
                component.StopAllCoroutines();
                Object.Destroy(component);
            }
        }
    }
}
