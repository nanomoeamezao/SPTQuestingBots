using Comfort.Common;
using EFT;
using QuestingBots.BotLogic.BotMonitor;
using QuestingBots.Components;
using QuestingBots.Controllers;
using QuestingBots.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace QuestingBots.Helpers
{
    public static class BotGroupHelpers
    {
        public static BotsGroup CreateGroup(BotOwner initialBot, BotZone zone, int targetMembersCount)
        {
            BotSpawner botSpawner = Singleton<IBotGame>.Instance.BotsController.BotSpawner;

            // --- From BotsGroup.GetGroupAndSetEnemies ---
            EPlayerSide side = initialBot.Profile.Info.Side;
            BotsGroup group = new BotsGroup(zone, botSpawner.BotGame, initialBot, botSpawner._deadBodiesController, true);
            group.TargetMembersCount = targetMembersCount;
            botSpawner.Groups.Add(zone, side, group, true);
            // ------------------------------------------

            group.Lock();

            return group;
        }

        public static BotOwner? GetNearestGroupMember(this BotOwner bot, out float distanceToNearestMember)
        {
            BotOwner? nearestMember = null;
            distanceToNearestMember = float.MaxValue;

            foreach (BotOwner member in bot.BotsGroup._members)
            {
                if (member.Id == bot.Id)
                {
                    continue;
                }

                float distance = Vector3.Distance(member.Position, bot.Position);
                if (distance < distanceToNearestMember)
                {
                    nearestMember = member;
                    distanceToNearestMember = distance;
                }
            }

            return nearestMember;
        }

        public static bool HasABoss(this BotOwner bot) => bot.BotFollower.HaveBoss && bot.BotFollower.BossToFollow.IsAlive;

        public static bool HasAQuestingBoss(this BotOwner bot)
        {
            if (!bot.HasABoss())
            {
                return false;
            }

            BotObjectiveManager? objectiveManager = bot.GetObjectiveManager();
            if (objectiveManager == null)
            {
                return false;
            }

            BotQuestingDecisionMonitor decisionMonitor = objectiveManager.BotMonitor.GetMonitor<BotQuestingDecisionMonitor>();
            return decisionMonitor.HasAQuestingBoss;
        }

        public static IEnumerable<BotOwner> FindZryachiyAndFollowers()
        {
            if (!Singleton<IBotGame>.Instantiated || (Singleton<IBotGame>.Instance.BotsController?.Bots?.BotOwners == null))
            {
                return Enumerable.Empty<BotOwner>();
            }

            return Singleton<IBotGame>.Instance.BotsController.Bots.BotOwners
                .Where(b => b.IsZryachiyOrFollower())
                .Where(b => !b.IsDead);
        }

        public static Player GetPlayer(this IPlayer player)
        {
            IEnumerable<Player> matchingPlayers = Singleton<GameWorld>.Instance.AllAlivePlayersList
                .Where(p => p.ProfileId == player?.ProfileId);

            if (matchingPlayers.Count() == 1)
            {
                return matchingPlayers.First();
            }

            return null!;
        }

        public static BotOwner GetBotOwner(this IPlayer player)
        {
            IEnumerable<BotOwner> matchingOwners = Singleton<IBotGame>.Instance.BotsController.Bots.BotOwners
                .Where(b => b.Profile.Id == player?.Profile?.Id);

            if (matchingOwners.Count() == 1)
            {
                return matchingOwners.First();
            }

            return null!;
        }

        public static void FormAlliance(this IPlayer iplayer, IPlayer playerToAlly)
        {
            if (iplayer == null)
            {
                return;
            }

            iplayer.GetBotOwner()?.BotsGroup?.FormAlliance(playerToAlly);
        }

        public static void FormAlliance(this BotsGroup playerGroup, IPlayer playerToAlly)
        {
            if ((playerGroup == null) || (playerToAlly == null))
            {
                return;
            }

            if (playerGroup.IsAlly(playerToAlly))
            {
                return;
            }

            playerGroup.SetHostility(playerToAlly, BotHostilityStatus.Ally, "Questing Bots temporary alliance");
            if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.BotHostilityChanges))
            {
                string members = string.Join(", ", playerGroup._members.Select(member => member.GetText()));
                ManagedSingleton<LoggingUtil>.Instance.LogDebug("Group containing " + members + " is temporarily allied with " + playerToAlly.GetText());
            }
        }

        public static void SetHostility(this BotsGroup group, IPlayer player, BotHostilityStatus status, string reason)
        {
            group.BotGroupHostility.UpdatePlayerHostilityCollection(player, new HostilityEvaluationResult(status, reason));
        }

        public static bool CanUsePatrolWay(this BotOwner bot, PatrolWay way)
        {
            if (way.PatrolType == PatrolType.reserved)
            {
                return false;
            }

            if (!way.HaveFreeSpace(bot) || !way.CanBeUsedByRole(bot.Profile.Info.Settings.Role))
            {
                return false;
            }

            return true;
        }
    }
}
