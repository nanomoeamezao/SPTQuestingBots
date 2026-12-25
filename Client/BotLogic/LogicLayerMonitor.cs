using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Comfort.Common;
using DrakiaXYZ.BigBrain.Brains;
using EFT;
using HarmonyLib;
using QuestingBots.Helpers;
using QuestingBots.Utils;
using UnityEngine;

namespace QuestingBots.BotLogic
{
    public class LogicLayerMonitor : MonoBehaviour
    {
        public LogicLayerMonitor(IntPtr pointer) : base(pointer) { }

        public string LayerName { get; private set; } = null!;

        private BotOwner botOwner = null!;
        private AICoreLayer<BotLogicDecision> layer = null!;
        private Stopwatch maxLayerSearchTimer = new Stopwatch();
        private Stopwatch canUseTimer = Stopwatch.StartNew();
        private Stopwatch lastRequestedTimer = new Stopwatch();
        private float maxLayerSearchTime = 300;

        public bool CanLayerBeUsed => layer?.IsActive == true;
        public double TimeSinceLastRequested => lastRequestedTimer.IsRunning ? lastRequestedTimer.ElapsedMilliseconds / 1000.0 : double.MaxValue;

        private static IReadOnlyList<Type>? _QuestingBotsBrainLayers = null;
        public static IReadOnlyList<Type> QuestingBotsBrainLayers
        {
            get
            {
                if ((_QuestingBotsBrainLayers == null) || (_QuestingBotsBrainLayers.Count == 0))
                {
                    _QuestingBotsBrainLayers = typeof(QuestingBotsPlugin).Assembly.GetTypes()
                        .Where(type => type.IsSubclassOf(typeof(BehaviorExtensions.CustomLayerDelayedUpdate)))
                        .ToList()
                        .AsReadOnly();
                }

                return _QuestingBotsBrainLayers;
            }
        }

        private static IReadOnlyList<string>? _QuestingBotsBrainLayerNames = null;
        public static IReadOnlyList<string> QuestingBotsBrainLayerNames
        {
            get
            {
                if ((_QuestingBotsBrainLayerNames == null) || (_QuestingBotsBrainLayerNames.Count == 0))
                {
                    _QuestingBotsBrainLayerNames = QuestingBotsBrainLayers.Select(x => x.Name).ToList().AsReadOnly();
                }

                return _QuestingBotsBrainLayerNames;
            }
        }

        public void Init(BotOwner _botOwner, string _layerName)
        {
            botOwner = _botOwner;
            LayerName = _layerName;

            maxLayerSearchTimer.Start();
        }

        public void Init(BotOwner _botOwner, string _layerName, float _maxLayerSearchTime)
        {
            maxLayerSearchTime = _maxLayerSearchTime * 1000;

            Init(_botOwner, _layerName);
        }

        protected void Update()
        {
            if ((botOwner == null) || (LayerName == null))
            {
                return;
            }

            if ((layer == null) && (maxLayerSearchTimer.ElapsedMilliseconds < maxLayerSearchTime))
            {
                layer = GetBrainLayerForBot(botOwner, LayerName);
            }
        }

        public bool IsLayerRequested()
        {
            // Check if the layer can be used by the bot (but not necessarily is in use)
            if (!CanLayerBeUsed)
            {
                return false;
            }

            // Check if the layer should be used by the bot
            bool isRequested = false;
            try
            {
                isRequested = layer?.ShallUseNow() == true;
            }
            catch (Exception ex)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Exception while checking if layer " + LayerName + " should be used for bot " + botOwner.GetText() + ": " + ex.Message);
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(ex.StackTrace);
            }

            if (isRequested)
            {
                lastRequestedTimer.Restart();
            }

            return isRequested;

        }

        public bool CanUseLayer(float minTimeFromLastUse)
        {
            // Only use the layer if enough time has passed from the last time it was used
            if (canUseTimer.ElapsedMilliseconds / 1000f < minTimeFromLastUse)
            {
                return false;
            }

            // Check if the layer should be used by the bot
            if (IsLayerRequested())
            {
                return true;
            }

            return false;
        }

        public void RestartCanUseTimer()
        {
            canUseTimer.Restart();
        }

        public string GetActiveLogicReason()
        {
            if (!CanLayerBeUsed)
            {
                return "";
            }

            AICoreActionResult<BotLogicDecision, CoreActionResultParams> lastDecision = layer.GetDecision();
            if (lastDecision.Reason == null)
            {
                return "";
            }

            return lastDecision.Reason;
        }

        public static ReadOnlyCollection<AICoreLayer<BotLogicDecision>> GetBrainLayersForBot(BotOwner botOwner)
        {
            var layerList = botOwner?.Brain?.BaseBrain?._activeLayers;
            return Array.AsReadOnly(layerList?.ToArray() ?? Array.Empty<AICoreLayer<BotLogicDecision>>());
        }

        public static IEnumerable<string> GetBrainLayerNamesForBot(BotOwner botOwner)
        {
            ReadOnlyCollection<AICoreLayer<BotLogicDecision>> brainLayers = GetBrainLayersForBot(botOwner);
            return brainLayers.Select(l => l.Name());
        }

        public static AICoreLayer<BotLogicDecision> GetBrainLayerForBot(BotOwner botOwner, string layerName)
        {
            // Get all of the brain layers assigned to the bot
            ReadOnlyCollection<AICoreLayer<BotLogicDecision>> brainLayers = GetBrainLayersForBot(botOwner);

            // Try to find the matching layer
            IEnumerable<AICoreLayer<BotLogicDecision>> matchingLayers = brainLayers.Where(l => l.Name() == layerName);
            if (!matchingLayers.Any())
            {
                return null!;
            }

            // Check if multiple layers with the same name exist in the list
            if (matchingLayers.Count() > 1)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("Found multiple brain layers with the name \"" + layerName + "\". Returning the first match.");
            }

            return matchingLayers.First();
        }

        // This checks if the brain layer CAN be used, not if it's currently being used
        public static bool IsBrainLayerActiveForBot(BotOwner botOwner, string layerName)
        {
            AICoreLayer<BotLogicDecision> brainLayer = GetBrainLayerForBot(botOwner, layerName);
            if (brainLayer == null)
            {
                //QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("Could not find brain layer with the name \"" + layerName + "\".");
                return false;
            }

            return brainLayer.IsActive;
        }

        private static string bigBrainCustomLayerWrapperTypeName = "DrakiaXYZ.BigBrain.Internal.CustomLayerWrapper";
        public static CustomLayer GetExternalCustomLayer(AICoreLayer<BotLogicDecision> layer)
        {
            if (layer == null)
            {
                return null!;
            }

            Assembly bigBrainAssembly = Assembly.GetAssembly(typeof(BrainManager));
            if (bigBrainAssembly == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Could get the BigBrain assembly");
                return null!;
            }

            Type customLayerWrapperType = bigBrainAssembly.GetType(bigBrainCustomLayerWrapperTypeName, false);
            if (customLayerWrapperType == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Could not find CustomLayerWrapper type");
                return null!;
            }

            FieldInfo customLayerField = AccessTools.Field(customLayerWrapperType, "customLayer");
            if (customLayerField == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Could not find customLayer field");
                return null!;
            }

            var cast = typeof(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)
                .GetMethod("TryCast", Type.EmptyTypes)?.MakeGenericMethod(customLayerWrapperType);
            object? wrapper = cast?.Invoke(layer, null);
            CustomLayer? customLayer = wrapper == null ? null : customLayerField.GetValue(wrapper) as CustomLayer;
            if (layer == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Could not get CustomLayer");
                return null!;
            }

            return customLayer;
        }

        public static AICoreLayer<BotLogicDecision> GetCurrentBrainLayer(BotOwner bot)
        {
            if (bot?.Brain?.BaseBrain == null)
            {
                throw new InvalidOperationException("Invalid base brain for bot " + bot.GetText());
            }

            return bot.Brain.BaseBrain.CurLayer;
        }
    }
}
