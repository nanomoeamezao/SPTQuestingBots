using UnityEngine;

namespace QuestingBots.BehaviorExtensions
{
    internal static class ManagedComponents
    {
        public static T GetOrAddManagedComponent<T>(this GameObject owner) where T : Component
        {
            var existing = owner.GetComponent<T>();
            return existing != null ? existing : owner.AddComponent<T>();
        }
    }
}
