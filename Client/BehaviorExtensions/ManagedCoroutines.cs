using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using UnityEngine;

namespace QuestingBots.BehaviorExtensions
{
    internal static class ManagedCoroutines
    {
        public static Coroutine StartManagedCoroutine(this MonoBehaviour owner, IEnumerator coroutine)
            => owner.StartCoroutine(coroutine.WrapToIl2Cpp());
    }
}
