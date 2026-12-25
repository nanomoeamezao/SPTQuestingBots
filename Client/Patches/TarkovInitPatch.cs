using QuestingBots.BehaviorExtensions;
using BepInEx;
using System.Diagnostics;
using Comfort.Common;
using EFT;
using EFT.AssetsManager;
using EFT.InputSystem;
using QuestingBots.Components;
using QuestingBots.ExternalMods;
using QuestingBots.Helpers;
using QuestingBots.Models;
using QuestingBots.Utils;
using SPTushonka.Reflection.Patching;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace QuestingBots.Patches
{
    public class TarkovInitPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(TarkovApplication).GetMethod(nameof(TarkovApplication.Init), BindingFlags.Public | BindingFlags.Instance);
        }

        [PatchPostfix]
        protected static void PatchPostfix(TarkovApplication __instance, IAssetsManager assetsManager, InputTree inputTree)
        {
            QuestingBotsPlugin.FinishGameInitialization(() =>
            {
                CheckGameVersion();
                ExternalModHandler.CheckForExternalMods();
                addQuestingBotsBrainLayers();
                __instance.gameObject.GetOrAddManagedComponent<QuestValidationComponent>();
            });
        }

        private static void CheckGameVersion()
        {
            int build = FileVersionInfo.GetVersionInfo(BepInEx.Paths.ExecutablePath).FilePrivatePart;
            if (build != 48982)
            {
                throw new InvalidOperationException($"Questing Bots requires EFT 48982. Current build is {build}");
            }

            SemanticVersionRange supported = SemanticVersionRange.Parse(ModInfo.SPT_VERSION_COMPATIBILITY);
            if (!GameCompatibilityCheckHelper.IsSPTWithinVersionRange(supported.MinVersion, supported.MaxVersion, out string current))
            {
                throw new InvalidOperationException($"Questing Bots {ModInfo.MOD_VERSION} requires SPT 5.0.0. Current SPT is {current}");
            }
        }

        private static void addQuestingBotsBrainLayers()
        {
            if (!QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Enabled)
            {
                return;
            }

            if (ExternalModHandler.SAINModInfo.IsInstalled)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("SAIN detected. Adjusting Questing Bots brain layer priorities...");
                BotBrainHelpers.AddQuestingBotsBrainLayers(QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BrainLayerPriorities.WithSAIN);
            }
            else
            {
                BotBrainHelpers.AddQuestingBotsBrainLayers(QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BrainLayerPriorities.WithoutSAIN);
            }
        }
    }
}
