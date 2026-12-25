using Comfort.Common;
using EFT;
using EFT.Game.Spawning;
using QuestingBots.Patches;
using QuestingBots.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QuestingBots.Helpers
{
    public static class RaidHelpers
    {
        public static bool ForcePScavs { get; set; } = false;

        private static GameTimer? Timer => Singleton<AbstractGame>.Instance?.GameTimer;

        private static RaidSettings? RaidSettings => TarkovApplication.Exist(out var application) ? application.CurrentRaidSettings : null;

        private static float SessionSeconds => Timer?.SessionTime is { HasValue: true } duration ? (float)duration.Value.TotalSeconds : 0f;

        public static bool IsScavRun => RaidSettings?.IsScav == true;
        public static float OriginalEscapeTimeSeconds => Math.Max(SessionSeconds, 60f * (RaidSettings?.SelectedLocation?.EscapeTimeLimit ?? 0));
        public static float InitialRaidTimeFraction => OriginalEscapeTimeSeconds > 0 && SessionSeconds > 0 ? SessionSeconds / OriginalEscapeTimeSeconds : 1f;
        public static float MinimumSurvivalTime => ManagedSingleton<ConfigUtil>.Instance.MinimumSurvivalSeconds;

        public static bool IsHostRaid() => Singleton<IBotGame>.Instantiated && Singleton<IBotGame>.Instance.BotsController?.IsEnable == true;

        public static bool HasRaidStarted() => Timer?.Status == GameTimer.EGameTimerStatus.Started;
        public static float GetRemainingRaidTimeSeconds() => Math.Max(0f, SessionSeconds - GetSecondsSinceSpawning());
        public static float GetRaidTimeRemainingFraction() => OriginalEscapeTimeSeconds > 0 && SessionSeconds > 0 ? GetRemainingRaidTimeSeconds() / OriginalEscapeTimeSeconds : 1f;
        public static float GetRaidElapsedSeconds() => Math.Max(0f, OriginalEscapeTimeSeconds - SessionSeconds) + GetSecondsSinceSpawning();
        public static float GetSecondsSinceSpawning() => Timer is { StartDateTime.HasValue: true } timer ? (float)timer.GetPastTime().TotalSeconds : 0f;

        public static bool IsBeginningOfRaid() => GetRaidTimeRemainingFraction() > 0.98;
        public static bool MinimumSurvivalTimeExceeded() => GetRaidElapsedSeconds() >= MinimumSurvivalTime;
        public static bool HumanPlayersRecentlySpawned() => GetSecondsSinceSpawning() < 5;

        public static bool IsDayInGame()
        {
            BotZonesLeaveController? botZonesLeaveController = Singleton<IBotGame>.Instance.BotsController?.ZonesLeaveController;
            if (botZonesLeaveController == null )
            {
                throw new InvalidOperationException("Could not retrieve BotZonesLeaveController");
            }

            var gameDateTime = GetNativeGameDateTime();
            return botZonesLeaveController.IsDayByHour(gameDateTime);
        }

        public static DateTime GetGameDateTime() => new(GetNativeGameDateTime().Ticks);

        private static Il2CppSystem.DateTime GetNativeGameDateTime()
        {
            if (Singleton<GameWorld>.Instance?.GameDateTime == null)
            {
                throw new InvalidOperationException("Could not get current game time");
            }

            return Singleton<GameWorld>.Instance.GameDateTime.Calculate();
        }

        public static bool ShouldSpawnPScavByChance()
        {
            if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.Enabled && QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.PScavs.Enabled)
            {
                return ForcePScavs;
            }

            if (!QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.AdjustPScavChance.Enabled)
            {
                return false;
            }

            double[][] chanceVsTimeRemainingFraction = QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.AdjustPScavChance.ChanceVsTimeRemainingFraction;
            float remainingRaidTimeFraction = GetRaidTimeRemainingFraction();

            double pScavChance = chanceVsTimeRemainingFraction.InterpolateForFirstCol(remainingRaidTimeFraction);

            System.Random random = new System.Random();
            if (random.NextDouble() * 100 < pScavChance)
            {
                return true;
            }

            return false;
        }
    }
}
