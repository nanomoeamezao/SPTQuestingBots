using EFT;
using EFT.Communications;
using HarmonyLib;
using Il2CppSystem.Threading.Tasks;
using QuestingBots.Utils;
using SPTushonka.Reflection.Patching;
using System;
using System.Reflection;

namespace QuestingBots.Patches
{
    internal sealed class RaidStartupGuardPatch : ModulePatch
    {
        private const string Recovery = "Install the matching Questing Bots client and server, or set bot_spawns.enabled to false and restart both.";
        internal static string? BlockReason { get; private set; } = $"Questing Bots startup has not completed. {Recovery}";

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(TarkovApplication), nameof(TarkovApplication.LocalGameMatching),
                new[] { typeof(TimeAndWeatherSettings), typeof(bool), typeof(Il2CppSystem.Threading.CancellationToken) });
        }

        internal static void AllowRaid() => BlockReason = null;

        internal static string? FinishInitialization(Action initialize, bool stockWavesAvailable)
        {
            try
            {
                initialize();
                AllowRaid();
                return null;
            }
            catch (Exception exception)
            {
                return ReportStartupFailure(exception, stockWavesAvailable);
            }
        }

        internal static string ReportStartupFailure(Exception exception, bool stockWavesAvailable)
        {
            string message = $"Questing Bots startup failed ({exception.Message}). {Recovery}";
            BlockReason = stockWavesAvailable ? null : message;
            return message;
        }

        [PatchPrefix]
        private static bool PatchPrefix(ref Task __result)
        {
            if (BlockReason is not { } failure)
            {
                return true;
            }

            ManagedSingleton<LoggingUtil>.Instance.LogError(failure);
            NotificationManager.DisplayWarningNotification(failure, ENotificationDurationType.Long);
            __result = Task.FromException(new Il2CppSystem.InvalidOperationException(failure));
            return false;
        }
    }
}
