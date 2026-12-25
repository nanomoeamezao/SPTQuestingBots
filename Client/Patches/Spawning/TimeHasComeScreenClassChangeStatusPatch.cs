using EFT.UI.Matchmaker;
using SPTushonka.Reflection.Patching;
using System;
using System.Reflection;

namespace QuestingBots.Patches.Spawning
{
    public class TimeHasComeScreenClassChangeStatusPatch : ModulePatch
    {
        private static MatchingProgressView? view;
        private static string? title;
        private static float? stageProgress;

        protected override MethodBase GetTargetMethod()
        {
            return typeof(MatchingProgressView).GetMethod(nameof(MatchingProgressView.UpdateStatus), Type.EmptyTypes)!;
        }

        [PatchPostfix]
        protected static void PatchPostfix(MatchingProgressView __instance)
        {
            view = __instance;
            DisplayStatus();
        }

        public static void ChangeStatus(string text, float? progress = null)
        {
            title = text;
            stageProgress = progress;
            DisplayStatus();
        }

        public static void RestorePreviousStatus()
        {
            title = null;
            stageProgress = null;
            if (view != null)
            {
                view.UpdateStatus();
            }
            view = null;
        }

        public static string GetWaitingForGeneratorsText(string botType) => $"Generating {botType}s";

        private static void DisplayStatus()
        {
            if (view == null || title == null)
            {
                return;
            }

            view._stageTitle.text = title;
            view._stageProgress.text = stageProgress?.ToString("P0") ?? string.Empty;
        }
    }
}
