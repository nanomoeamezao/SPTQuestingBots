using Comfort.Common;
using EFT;
using QuestingBots.Helpers;
using QuestingBots.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace QuestingBots.ExternalMods.Functions.Loot
{
    public class InternalLootFunction : AbstractLootFunction
    {
        public override string MonitoredLayerName => "Looting";

        private float _suppressLootUntil;

        public InternalLootFunction(BotOwner _botOwner) : base(_botOwner)
        {
            
        }

        public override bool IsSearchingForLoot()
        {
            return false;
        }

        public override bool IsLooting()
        {
            if (Time.time < _suppressLootUntil)
            {
                return false;
            }

            BotOwner.ItemTaker.RefreshClosestItems();
            if (BotOwner.ItemTaker.HaveItemToTake())
            {
                return true;
            }

            BotOwner.DeadBodyWork.UpdateCheck();
            if (BotOwner.DeadBodyWork.ShallUse)
            {
                return true;
            }

            float maxDistance = 0.7f * QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuestingRequirements.BreakForLooting.MaxDistanceFromBoss;
            BotOwner.PatrollingData.LootData.UpdateFindNextLootPoint(maxDistance);

            if (!BotOwner.InLootClusterRadius())
            {
                return false;
            }
            return BotOwner.PatrollingData.LootData.ClusterLootingNow();
        }

        public override bool TryPreventBotFromLooting(float duration)
        {
            _suppressLootUntil = Time.time + Mathf.Max(duration, 0f);
            var lootData = BotOwner.PatrollingData.LootData;
            if (duration > 0f)
            {
                lootData.CancelLootingProcessIfNeeded();
                lootData._nextCheck = _suppressLootUntil;
            }
            else
            {
                lootData._nextCheck = 0f;
            }

            return true;
        }

        public override bool TryForceBotToScanLoot()
        {
            //LogLootClusterDistance();

            TryPreventBotFromLooting(0f);

            if (!BotOwner.TrySetNewTargetLootCluster())
            {
                return false;
            }

            //LogLootClusterDistance();

            return true;
        }

        private void LogLootClusterDistance()
        {
            Vector3? targetLootClusterPosition = BotOwner.PatrollingData.LootData.TargetLootCluster?.CenterPosition;
            if (targetLootClusterPosition != null)
            {
                float distanceToLootCluster = Vector3.Distance(BotOwner.Position, targetLootClusterPosition.Value);
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogDebug(BotOwner.GetText() + " will loot around " + targetLootClusterPosition.Value + " (" + distanceToLootCluster + "m away)");
            }
        }
    }
}
