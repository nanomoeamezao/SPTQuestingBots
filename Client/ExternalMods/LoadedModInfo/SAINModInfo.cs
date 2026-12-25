using Comfort.Common;
using DrakiaXYZ.BigBrain.Brains;
using EFT;
using HarmonyLib;
using QuestingBots.Configuration;
using QuestingBots.ExternalMods.Functions.Extract;
using QuestingBots.ExternalMods.Functions.Hearing;
using QuestingBots.ExternalMods.Interop;
using QuestingBots.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace QuestingBots.ExternalMods.LoadedModInfo
{
    public class SAINModInfo : AbstractExternalModInfo
    {
        public override string GUID { get; } = "me.sol.sain";

        private static readonly Type? _extractSettingsRoot = Type.GetType("SAIN.Preset.Shared.GlobalSettings.GlobalSettingsClass, SAIN.Preset.Shared");
        private bool _loggedExtractionFallback;

        private Dictionary<string, int> minimumBrainLayerPrioritiesForBrains = new Dictionary<string, int>();
        private Dictionary<string, MinMaxConfig> searchTimeAfterCombatForBrains = new Dictionary<string, MinMaxConfig>();

        public static bool IsSAINLayer(string layerName) => layerName.StartsWith("SAIN");

        public override bool CheckInteropAvailability()
        {
            if (SAINInterop.Init())
            {
                CanUseInterop = true;

                if (ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.Enabled)
                {
                    ForceSainToDetectQuestingBots();
                }
            }
            else
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("SAIN Interop not detected. Will instruct bots to extract using vanilla EFT behavior.");
            }

            return CanUseInterop;
        }

        private void ForceSainToDetectQuestingBots()
        {
            Type? sainModDetection = Type.GetType("SAIN.ModDetection, SAIN");
            if (sainModDetection == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Cannot find type SAIN.ModDetection");
                return;
            }

            PropertyInfo questingBotsLoadedProperty = AccessTools.Property(sainModDetection, "QuestingBotsLoaded");
            if (questingBotsLoadedProperty == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Cannot find property SAIN.ModDetection.QuestingBotsLoaded");
                return;
            }


            bool currentValue = questingBotsLoadedProperty.GetValue(null) is true;
            if (!currentValue)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("Forcing SAIN to detect Questing Bots");
                questingBotsLoadedProperty.SetValue(null, true);
            }
        }

        private string? GetExtractionFallbackReason()
        {
            if (!SAINInterop.CanExtract())
            {
                return "SAIN extraction API is incompatible. Install the matching SAIN 4.5.1 build.";
            }

            var settings = _extractSettingsRoot?.GetField("Instance")?.GetValue(null);
            var general = settings?.GetType().GetField("General")?.GetValue(settings);
            var extract = general?.GetType().GetField("Extract")?.GetValue(general);
            var toggle = extract?.GetType().GetField("SAIN_EXTRACT_TOGGLE")?.GetValue(extract);
            return toggle switch
            {
                true => null,
                false => "SAIN extraction is disabled. To use it, enable SAIN Extract Behavior and restart the game.",
                _ => "SAIN extraction settings could not be read. Install the matching SAIN 4.5.1 build.",
            };
        }

        public override AbstractExtractFunction CreateExtractFunction(BotOwner _botOwner)
        {
            if (!CanUseInterop || !QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.ExtractionRequirements.UseSAINForExtracting)
            {
                return base.CreateExtractFunction(_botOwner);
            }

            var fallbackReason = GetExtractionFallbackReason();
            if (fallbackReason is not null)
            {
                if (!_loggedExtractionFallback)
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning($"Using EFT extraction. {fallbackReason}");
                    _loggedExtractionFallback = true;
                }

                return base.CreateExtractFunction(_botOwner);
            }

            return new SAINExtractFunction(_botOwner);
        }

        public override AbstractHearingFunction CreateHearingFunction(BotOwner _botOwner)
        {
            if (!CanUseInterop)
            {
                return base.CreateHearingFunction(_botOwner);
            }

            return new SAINHearingFunction(_botOwner);
        }

        public MinMaxConfig GetSearchTimeAfterCombat(string brainName)
        {
            if (searchTimeAfterCombatForBrains.TryGetValue(brainName, out MinMaxConfig searchTime))
            {
                return searchTime;
            }

            MinMaxConfig minMax = QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuestingRequirements.SearchTimeAfterCombat.PrioritizedQuesting;
            if (GetMinimumLayerPriority(brainName) > QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BrainLayerPriorities.WithSAIN.Questing)
            {
                minMax = QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuestingRequirements.SearchTimeAfterCombat.PrioritizedSAIN;
            }

            searchTimeAfterCombatForBrains.Add(brainName, minMax);
            return minMax;
        }

        public int GetMinimumLayerPriority(string brainName)
        {
            if (minimumBrainLayerPrioritiesForBrains.TryGetValue(brainName, out int minimumPriority))
            {
                return minimumPriority;
            }

            minimumPriority = findMinimumLayerPriority(brainName);
            minimumBrainLayerPrioritiesForBrains.Add(brainName, minimumPriority);

            return minimumPriority;
        }

        private int findMinimumLayerPriority(string brainName)
        {
            if (!CanUseInterop)
            {
                return -1;
            }

            IEnumerable<int> sainBrainLayerPrioritiesForBotRole = BrainManager.CustomLayersReadOnly
                    .Where(l => l.Value.customLayerType.FullName.StartsWith("SAIN."))
                    .Where(l => l.Value.CustomLayerBrains.Contains(brainName))
                    .Select(i => i.Value.customLayerPriority);

            if (sainBrainLayerPrioritiesForBotRole.Any())
            {
                return sainBrainLayerPrioritiesForBotRole.Min();
            }
            else
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("No SAIN brain layers found for brain type " + brainName);
            }

            return -1;
        }
    }
}
