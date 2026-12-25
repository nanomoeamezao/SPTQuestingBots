using BepInEx.Unity.IL2CPP.Utils.Collections;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using SPTushonka.Reflection.Patching;
using Comfort.Common;
using EFT;
using HarmonyLib;
using QuestingBots.Components.Spawning;
using UnityEngine;
using QuestingBots.Utils;
using EFT.Communications;

namespace QuestingBots.Patches.Spawning
{
    public class GameStartPatch : ModulePatch
    {
        public static event Action? OnWaitForBotGeneratorsProgressChanged = null;
        public static bool IsDelayingGameStart { get; private set; } = false;

        private static readonly List<BossLocationSpawn> missedBossWaves = new List<BossLocationSpawn>();


        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(LocalGame), nameof(LocalGame.SessionRun), new[] { typeof(Il2CppSystem.Action) });
        }

        [PatchPostfix]
        protected static void PatchPostfix(ref Il2CppSystem.Collections.IEnumerator __result, LocalGame __instance)
        {
            var world = Singleton<GameWorld>.Instance;
            var manager = world?.GetComponent<BotGenerationManager>();
            if (manager == null || !manager.SchedulerInitialized)
            {
                __result = AbortRaidStartup(manager?.SchedulerStartupError ?? "The bot scheduler did not initialize for this game world").WrapToIl2Cpp();
                return;
            }

            if (!IsDelayingGameStart)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("The game start is not being delayed");
                return;
            }

            var original = __result;
            __result = StartAfterBotGeneration(original, manager).WrapToIl2Cpp();

            if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
            {
                WriteSpawnMessages(__instance);
            }
        }

        public static void DelayGameStart()
        {
            missedBossWaves.Clear();
            IsDelayingGameStart = true;
        }

        public static void AddMissedBossWave(BossLocationSpawn wave)
        {
            missedBossWaves.Add(wave);
        }

        private static IEnumerator StartAfterBotGeneration(Il2CppSystem.Collections.IEnumerator original, BotGenerationManager manager)
        {
            yield return WaitForBotGenerators();
            if (manager == null || !manager.SchedulerInitialized)
            {
                yield break;
            }

            if (BotGenerator.RaidGenerationError is { } error)
            {
                yield return AbortRaidStartup(error);
                yield break;
            }

            while (original.MoveNext())
            {
                yield return original.Current;
            }
        }

        private static IEnumerator AbortRaidStartup(string error)
        {
            string message = $"Questing Bots stopped raid startup: {error}. Install the matching pair or turn off bot_spawns.enabled and restart both.";
            ManagedSingleton<LoggingUtil>.Instance.LogError(message);
            NotificationManager.DisplayWarningNotification(message, ENotificationDurationType.Long);
            yield break;
        }

        public static IEnumerator WaitForBotGenerators(Action? onComplete = null)
        {
            const float waitIterationDuration = 100;
            WaitForSeconds waitForSeconds = new WaitForSeconds(waitIterationDuration / 1000f);
            bool hadToWait = false;

            while (BotGenerator.RemainingBotGenerators > 0)
            {
                if (!hadToWait)
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo($"Waiting for {BotGenerator.RemainingBotGenerators} bot generators...");
                }
                hadToWait = true;

                yield return waitForSeconds;

                string screenMessageText = TimeHasComeScreenClassChangeStatusPatch.GetWaitingForGeneratorsText(BotGenerator.CurrentBotGeneratorType);
                TimeHasComeScreenClassChangeStatusPatch.ChangeStatus(screenMessageText, BotGenerator.CurrentBotGeneratorProgress / 100f);

                if (OnWaitForBotGeneratorsProgressChanged != null)
                {
                    OnWaitForBotGeneratorsProgressChanged();
                }
            }

            if (hadToWait)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("All bot generators have finished.");
            }

            TimeHasComeScreenClassChangeStatusPatch.RestorePreviousStatus();

            if (OnWaitForBotGeneratorsProgressChanged != null)
            {
                OnWaitForBotGeneratorsProgressChanged();
            }

            IsDelayingGameStart = false;
            if (BotGenerator.RaidGenerationError == null)
            {
                SpawnMissedBossWaves();
            }

            onComplete?.Invoke();
        }

        private static void SpawnMissedBossWaves()
        {
            if (!missedBossWaves.Any())
            {
                return;
            }

            if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Spawning missed boss waves...");
            }

            foreach (BossLocationSpawn missedBossWave in missedBossWaves)
            {
                Singleton<IBotGame>.Instance.BotsController.ActivateBotsByWave(missedBossWave);
            }

            if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Spawned all missed boss waves");
            }
        }

        public static void WriteSpawnMessages(LocalGame game)
        {
            WavesSpawnScenario? wavesSpawnScenario = game._wavesSpawnScenario;
            if (wavesSpawnScenario?.SpawnWaves == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("WavesSpawnScenario has no BotWaveDataClass waves");

                return;
            }

            foreach (SpawnWave wave in wavesSpawnScenario.SpawnWaves)
            {
                if (wave.BotsCount == 0)
                {
                    continue;
                }

                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo($"BotWaveDataClass at {wave.Time}s: {wave.BotsCount} bots of type {wave.WildSpawnType}");
            }
        }
    }
}
