using Comfort.Common;
using EFT;
using EFT.Airdrop;
using EFT.SynchronizableObjects;
using SPTushonka.Reflection.Patching;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AI;

namespace QuestingBots.Patches
{
    internal class AirdropLandPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            // Called when eairdropFallingStage_0=EAirdropFallingStage.Landed in ManualUpdate()
            return typeof(ClientAirDrop).GetMethod(nameof(ClientAirDrop.CheckSurface), BindingFlags.Public | BindingFlags.Instance);
        }

        [PatchPostfix]
        protected static void PatchPostfix(ClientAirDrop __instance)
        {
            // Do not run this on Fika client machines
            if (!Helpers.RaidHelpers.IsHostRaid())
            {
                return;
            }

            var syncObject = __instance._syncObject;
            if (syncObject == null || syncObject.CollisionCollider == null) return;
            AddNavMeshObstacle(syncObject);

            Vector3 airdropPosition = syncObject.transform.position;
            Bounds airdropBounds = syncObject.CollisionCollider.bounds;
            Singleton<GameWorld>.Instance.GetComponent<Components.BotQuestBuilder>().StartAddAirdropChaserQuest(airdropPosition, airdropBounds);
        }

        private static void AddNavMeshObstacle(AirdropSynchronizableObject syncObject)
        {
            NavMeshObstacle navMeshObstacle = syncObject.gameObject.GetOrAddComponent<NavMeshObstacle>();
            navMeshObstacle.size = syncObject.CollisionCollider.bounds.size;
            navMeshObstacle.carving = true;
        }
    }
}
