using QuestingBots.BehaviorExtensions;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.Game.Spawning;
using QuestingBots.Controllers;
using QuestingBots.Helpers;
using QuestingBots.Patches.Spawning;
using QuestingBots.Utils;
using UnityEngine;

namespace QuestingBots.Components.Spawning
{
    public abstract class BotGenerator : MonoBehaviour
    {
        public bool IsSpawningBots { get; private set; } = false;
        internal bool IsInitialized { get; private set; }
        internal string? InitializationError { get; private set; }
        public string BotTypeName { get; private set; } = "???";
        public bool HasGeneratedBots { get; private set; } = false;
        public int MaxGeneratedBots { get; private set; } = 0;
        public int GeneratedBotCount { get; private set; } = 0;

        public bool WaitForInitialBossesToSpawn { get; protected set; } = true;
        public int MaxAliveBots { get; protected set; } = 10;
        public float RetryTimeSeconds { get; protected set; } = 10;

        protected readonly List<Models.BotSpawnInfo> BotGroups = new List<Models.BotSpawnInfo>();

        protected List<SpawnPointParams> PendingSpawnPoints = new List<SpawnPointParams>();

        private readonly Stopwatch retrySpawnTimer = Stopwatch.StartNew();
        private readonly Stopwatch updateTimer = Stopwatch.StartNew();
        private readonly System.Random random = new System.Random();

        public static int RemainingBotGenerators { get; private set; } = 0;
        public static int CurrentBotGeneratorProgress { get; private set; } = 0;
        public static string CurrentBotGeneratorType { get; private set; } = "???";

        public static string? RaidGenerationError { get; private set; }


        private static System.Threading.CancellationTokenSource? raidCancellation;
        private static readonly List<Func<Task>> botGeneratorList = new List<Func<Task>>();
        private static readonly Dictionary<Func<BotGenerator>, bool> registeredBotGenerators = new Dictionary<Func<BotGenerator>, bool>();

        public IReadOnlyCollection<Models.BotSpawnInfo> GetBotGroups() => BotGroups.AsReadOnly();
        public bool HasRemainingSpawns => !HasGeneratedBots || BotGroups.Any(g => !g.HaveAllBotsSpawned);
        public int SpawnedGroupCount => BotGroups.Count(g => g.HaveAllBotsSpawned);
        public int RemainingGroupsToSpawnCount => BotGroups.Count(g => !g.HaveAllBotsSpawned);
        public int MaxBotsToGenerate => Math.Min(MaxAliveBots, MaxGeneratedBots - GeneratedBotCount);
        public int GeneratorProgress => 100 * GeneratedBotCount / MaxGeneratedBots;

        protected BotGenerator(IntPtr pointer, string _botTypeName) : base(pointer)
        {
            BotTypeName = _botTypeName;
        }

        protected abstract int GetMaxGeneratedBots();
        protected abstract int GetNumberOfBotsAllowedToSpawn();
        protected abstract bool CanSpawnBots();
        protected abstract Task<Models.BotSpawnInfo> GenerateBotGroupTask();
        protected abstract IEnumerable<Vector3> GetSpawnPositionsForBotGroup(Models.BotSpawnInfo botGroup);

        /// <summary>
        /// Called whenever Unity's Awake() method runs
        /// </summary>
        protected abstract void Init();
        private void Awake()
        {
            try
            {
                MaxGeneratedBots = GetMaxGeneratedBots();
                Init();
                botGeneratorList.Add(generateAllBotsTask(GenerateBotGroupTask));
                IsInitialized = true;
            }
            catch (Exception exception)
            {
                InitializationError = exception.Message;
                ManagedSingleton<LoggingUtil>.Instance.LogError(exception.ToString());
            }
        }

        /// <summary>
        /// Called whenever Unity's Update() method runs
        /// </summary>
        protected abstract void Refresh();
        private void Update()
        {
            Refresh();
            update_Internal();
        }

        private void update_Internal()
        {
            if (!IsSpawningBots)
            {
                PendingSpawnPoints.Clear();
            }

            // Reduce the performance impact
            if (updateTimer.ElapsedMilliseconds < 50)
            {
                return;
            }
            updateTimer.Restart();

            // If the previous attempt to spawn a bot failed, wait a minimum amount of time before trying again
            if (retrySpawnTimer.ElapsedMilliseconds < RetryTimeSeconds * 1000)
            {
                return;
            }

            if (!CanSpawnBots() || !AllowedToSpawnBots())
            {
                return;
            }

            this.StartManagedCoroutine(spawnBotGroups(BotGroups.ToArray()));
        }

        public static void RegisterBotGenerator<T>(bool isPScavGenerator = false) where T : BotGenerator
        {
            registeredBotGenerators.Add(() => Singleton<GameWorld>.Instance.gameObject.GetOrAddManagedComponent<T>(), isPScavGenerator);
        }

        public static bool PlayerWantsBotsInRaid()
        {
            RaidSettings raidSettings = Singleton<GameWorld>.Instance.GetComponent<LocationData>().CurrentRaidSettings;
            if (raidSettings == null)
            {
                return false;
            }

            return raidSettings.BotSettings.BotAmount != EFT.Bots.EBotAmount.NoBots;
        }

        public void AddNewBotGroup(Models.BotSpawnInfo newGroup)
        {
            BotGroups.Add(newGroup);
        }

        public IReadOnlyCollection<BotOwner> GetSpawnGroupMembers(BotOwner bot)
        {
            IEnumerable<Models.BotSpawnInfo> matchingSpawnGroups = BotGroups.Where(g => g.SpawnedBots.Contains(bot));
            if (matchingSpawnGroups.Count() == 0)
            {
                return new ReadOnlyCollection<BotOwner>(new BotOwner[0]);
            }
            if (matchingSpawnGroups.Count() > 1)
            {
                throw new InvalidOperationException("There is more than one " + BotTypeName + " group with bot " + bot.GetText());
            }

            IEnumerable<BotOwner> botFriends = matchingSpawnGroups.First().SpawnedBots.Where(i => i.Profile.Id != bot.Profile.Id);
            return new ReadOnlyCollection<BotOwner>(botFriends.ToArray());
        }

        public bool AllowedToSpawnBots()
        {
            if (!HasGeneratedBots || IsSpawningBots || !HasRemainingSpawns)
            {
                return false;
            }

            if (!CanSpawnAdditionalBots())
            {
                return false;
            }

            if (WaitForInitialBossesToSpawn && !HaveInitialBossWavesSpawned())
            {
                return false;
            }

            // Ensure the raid is progressing before running anything
            float timeSinceSpawning = RaidHelpers.GetSecondsSinceSpawning();
            if (timeSinceSpawning < 0.01)
            {
                return false;
            }

            return true;
        }

        public bool HaveInitialBossWavesSpawned()
        {
            if (!PlayerWantsBotsInRaid())
            {
                return true;
            }

            // Factory is too small to wait for bosses or the delay in bot spawns may be noticed
            if (Singleton<GameWorld>.Instance.GetComponent<LocationData>().CurrentLocation.Name.ToLower().Contains("factory"))
            {
                return true;
            }

            if (Controllers.BotRegistrationManager.SpawnedBotCount < BotRegistrationManager.ZeroWaveTotalBotCount)
            {
                return false;
            }

            return true;
        }

        public IEnumerable<BotOwner> AliveBots()
        {
            foreach (Models.BotSpawnInfo botSpawnInfo in BotGroups)
            {
                IEnumerable<BotOwner> aliveBots = botSpawnInfo.SpawnedBots
                    .Where(b => (b != null) && !b.IsDead);
                
                foreach (BotOwner aliveBot in aliveBots)
                {
                    yield return aliveBot;
                }
            }
        }

        public bool CanSpawnAdditionalBots() => BotsAllowedToSpawnForGeneratorType() > 0;

        public int BotsAllowedToSpawnForGeneratorType()
        {
            return MaxAliveBots - AliveBots().Count();
        }

        public int RemainingBotsToSpawn()
        {
            int remainingBots = 0;
            foreach (Models.BotSpawnInfo botSpawnInfo in BotGroups)
            {
                remainingBots += botSpawnInfo.RemainingBotsToSpawn;
            }

            return remainingBots;
        }

        internal static void EndRaid()
        {
            raidCancellation?.Cancel();
            raidCancellation?.Dispose();
            raidCancellation = null;

            botGeneratorList.Clear();
            TryLoadBotsProfilesOnStartPatch.GenerateBotsTasks.Clear();
            CurrentBotGeneratorType = "???";
            CurrentBotGeneratorProgress = 0;
            RemainingBotGenerators = 0;
            RaidGenerationError = null;
            RaidHelpers.ForcePScavs = false;
        }

        internal static void RunBotGenerationTasks(BotGenerationManager botGenerationManager, LocationData location)
        {
            raidCancellation?.Cancel();
            raidCancellation?.Dispose();
            raidCancellation = new System.Threading.CancellationTokenSource();
            RaidGenerationError = null;
            RaidSettings raidSettings = location.CurrentRaidSettings;

            foreach (Func<BotGenerator> registerBotGenerator in registeredBotGenerators.Keys)
            {
                // Do not enable the bot generator if it's for PScavs and the location does not allow PScavs
                if (registeredBotGenerators[registerBotGenerator] && raidSettings.SelectedLocation.DisabledForScav)
                {
                    continue;
                }

                BotGenerator botGenerator = registerBotGenerator();
                if (botGenerator == null || !botGenerator.IsInitialized)
                {
                    throw new InvalidOperationException(botGenerator?.InitializationError ?? "A Questing Bots spawner did not initialize");
                }
                botGenerationManager.AddActiveBotGenerator(botGenerator);
            }

            var generators = botGeneratorList.ToArray();
            botGeneratorList.Clear();
            RemainingBotGenerators = generators.Length;
            var cancellationToken = raidCancellation.Token;
            botGenerationManager.InitializeScheduler(() => runBotGenerationTasks(generators, cancellationToken));
        }

        private static async Task runBotGenerationTasks(Func<Task>[] generators, System.Threading.CancellationToken cancellationToken)
        {
            try
            {
                var presetDeadline = Stopwatch.StartNew();
                while (TryLoadBotsProfilesOnStartPatch.RemainingBotGenerationTasks > 0)
                {
                    if (presetDeadline.Elapsed > TimeSpan.FromSeconds(60))
                    {
                        throw new TimeoutException("EFT bot profile preparation exceeded 60 seconds");
                    }
                    await Task.Delay(100, cancellationToken);
                }

                foreach (Func<Task> generator in generators)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await generator();
                    cancellationToken.ThrowIfCancellationRequested();
                    RemainingBotGenerators--;
                }
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                RaidGenerationError = exception.Message;
                ManagedSingleton<LoggingUtil>.Instance.LogErrorToServerConsole($"Questing Bots could not prepare raid bots: {exception.Message}");
            }
            finally
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    RemainingBotGenerators = 0;
                }
            }
        }

        private Func<Task> generateAllBotsTask(Func<Task<Models.BotSpawnInfo>> generateBotGroupAction)
        {
            return async () =>
            {
                try
                {
                    CurrentBotGeneratorType = BotTypeName;
                    CurrentBotGeneratorProgress = 0;

                    if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
                    {
                        QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Generating " + MaxGeneratedBots + " " + BotTypeName + "s...");
                    }

                    while (GeneratedBotCount < MaxGeneratedBots)
                    {
                        CurrentBotGeneratorProgress = GeneratorProgress;

                        Models.BotSpawnInfo group = await generateBotGroupAction();

                        BotGroups.Add(group);
                        GeneratedBotCount += group.GeneratedBotCount;
                    }

                    if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
                    {
                        QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Generating " + MaxGeneratedBots + " " + BotTypeName + "s...done.");
                    }
                }
                catch (Exception e)
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(e.Message);
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(e.StackTrace);
                    throw;
                }
                finally
                {
                    if (GeneratedBotCount < MaxGeneratedBots)
                    {
                        QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogErrorToServerConsole("Only " + GeneratedBotCount + " of " + MaxGeneratedBots + " " + BotTypeName + "s were generated due to an error.");
                    }

                    HasGeneratedBots = true;
                }
            };
        }

        protected async Task<Models.BotSpawnInfo> GenerateBotGroup(WildSpawnType spawnType, BotDifficulty botdifficulty, int bots)
        {
            BotSpawner botSpawnerClass = Singleton<IBotGame>.Instance.BotsController.BotSpawner;
            IBotCreator ibotCreator = botSpawnerClass._botCreator;

            if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Generating " + botdifficulty.ToString() + " " + BotTypeName + " group (Number of bots: " + bots + ")...");
            }

            var cancellationToken = raidCancellation?.Token ?? default;
            Models.BotSpawnInfo botSpawnInfo = null!;
            for (int attempt = 0; attempt < 3 && botSpawnInfo == null; attempt++)
            {
                try
                {
                    await Task.Delay(5, cancellationToken);

                    // Starting with SPT 3.11, bots are cached via the client, and the client expects this to always be EPlayerSide.Savage. SPT later fixes it in a patch.
                    //EPlayerSide spawnSide = spawnType.GetPlayerSide();
                    EPlayerSide spawnSide = EPlayerSide.Savage;

                    GetProfileDataParams botProfileData = new GetProfileDataParams(spawnSide, spawnType, botdifficulty, 0f, null);
                    var request = BotCreationData.Create(botProfileData, ibotCreator, bots, botSpawnerClass);
                    var requestDeadline = Stopwatch.StartNew();
                    while (!request.IsCompleted)
                    {
                        if (requestDeadline.Elapsed > TimeSpan.FromSeconds(45))
                        {
                            throw new TimeoutException($"Timed out generating a {BotTypeName} group");
                        }
                        await Task.Delay(10, cancellationToken);
                    }
                    BotCreationData botSpawnData = request.GetAwaiter().GetResult();

                    if (botSpawnData.Profiles.Count != bots)
                    {
                        QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("Requested " + bots + " " + BotTypeName + "s but only " + botSpawnData.Profiles.Count + " were generated. Trying again...");
                        continue;
                    }

                    botSpawnInfo = new Models.BotSpawnInfo(botSpawnData, this);

                    if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
                    {
                        string profileListText = string.Join(", ", botSpawnData.Profiles.Select(p => p.GetFullName()));
                        QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo($"Generating {botdifficulty} {BotTypeName} group (Number of bots: {bots})...done. ({profileListText})");
                    }
                }
                catch (NullReferenceException nre)
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("Generating " + botdifficulty.ToString() + " " + BotTypeName + " group (Number of bots: " + bots + ")...failed. Trying again...");

                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(nre.Message);
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(nre.StackTrace);

                    continue;
                }
                catch (Exception)
                {
                    throw;
                }
            }

            return botSpawnInfo ?? throw new InvalidOperationException($"Could not generate {bots} {BotTypeName} profiles after three attempts");
        }

        protected BotDifficulty GetBotDifficulty(EFT.Bots.EBotDifficulty raidDifficulty, double[][] difficultyChances)
        {
            if (raidDifficulty != EFT.Bots.EBotDifficulty.AsOnline)
            {
                return raidDifficulty.ToBotDifficulty();
            }

            return (BotDifficulty)Math.Round(difficultyChances.GetValueFromTotalChanceFraction(random.NextDouble()));
        }

        protected bool BotsAllowedToSpawnInCurrentLocation(Configuration.BotSpawnTypeConfig botSpawnType)
        {
            Components.LocationData locationData = Singleton<GameWorld>.Instance.GetComponent<Components.LocationData>();
            return !botSpawnType.DisabledMaps.Contains(locationData.CurrentLocation.Id, StringComparer.OrdinalIgnoreCase);
        }

        protected void SetMaxAliveBots()
        {
            if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.MaxAliveBots.UseMapLobbySize)
            {
                Configuration.MinMaxConfig minMaxPlayerCount = GetMinMaxPmcCount();
                MaxAliveBots = Math.Max(1, (int)minMaxPlayerCount.Max - 1);

                return;
            }

            MaxAliveBots = GetMaxAliveBotsOverride();
        }

        protected Configuration.MinMaxConfig GetMinMaxPmcCount()
        {
            Components.LocationData locationData = Singleton<GameWorld>.Instance.GetComponent<Components.LocationData>();

            // Choose the number of initial PMC's to spawn
            int pmcOffset = RaidHelpers.IsScavRun ? 0 : 1;
            int minPlayers = locationData.CurrentLocation.MinPlayers - pmcOffset;
            int maxPlayers = locationData.CurrentLocation.MaxPlayers - pmcOffset;

            return new Configuration.MinMaxConfig(minPlayers, maxPlayers);
        }

        protected int GetMaxAliveBotsOverride()
        {
            string locationID = Singleton<GameWorld>.Instance.GetComponent<Components.LocationData>().CurrentLocation.Id.ToLower();

            if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.MaxAliveBots.OverridesIfNotUsingLobbySize.ContainsKey(locationID))
            {
                return QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.MaxAliveBots.OverridesIfNotUsingLobbySize[locationID];
            }

            if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.MaxAliveBots.OverridesIfNotUsingLobbySize.ContainsKey("default"))
            {
                return QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.BotSpawns.MaxAliveBots.OverridesIfNotUsingLobbySize["default"];
            }

            throw new InvalidOperationException("Could not find override for MaxAliveBots for " + locationID);
        }

        protected double GetLobbySizeMultiplier(Configuration.BotSpawnTypeConfig botSpawnType)
        {
            if (botSpawnType.LobbySizeReduction.AlwaysUseFullLobbies)
            {
                return 1;
            }

            bool shouldReduceForNighttime = ShouldReduceForNighttime(botSpawnType);
            if (shouldReduceForNighttime)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogDebug("Applying nighttime lobby-size reductions...");
            }

            double chanceOfFullLobby = GetChanceOfFullDaytimeLobby(botSpawnType);
            if (shouldReduceForNighttime)
            {
                chanceOfFullLobby *= (100 - botSpawnType.LobbySizeReduction.NighttimeReductions.ChancePercentage) / 100.0;
            }
            if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogDebug("Chance of full lobby for " + BotTypeName + "s: " + chanceOfFullLobby + "%");
            }

            if (chanceOfFullLobby > random.Next(0, 99))
            {
                if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogDebug("A full lobby of " + BotTypeName + "s will spawn");
                }

                return 1;
            }

            double minPercentOfFullLobby = GetMinPercentOfFullDaytimeLobby(botSpawnType);
            if (shouldReduceForNighttime)
            {
                minPercentOfFullLobby *= (100 - botSpawnType.LobbySizeReduction.NighttimeReductions.SizePercentage) / 100.0;
            }
            if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogDebug("Minimum percent of full lobby for " + BotTypeName + "s: " + minPercentOfFullLobby + "%");
            }

            int lobbySizeMultiplier = random.Next((int)minPercentOfFullLobby, 100);
            //if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("The " + BotTypeName + " lobby size will be reduced by " + (100 - lobbySizeMultiplier) + "%");
            }

            return lobbySizeMultiplier / 100.0;
        }

        protected bool ShouldReduceForNighttime(Configuration.BotSpawnTypeConfig botSpawnType)
        {
            if (!botSpawnType.LobbySizeReduction.NighttimeReductions.Enabled)
            {
                return false;
            }

            string lowercaseLocationName = Singleton<GameWorld>.Instance.GetComponent<LocationData>().CurrentLocation.Name.ToLower();
            if ((lowercaseLocationName == "laboratory") ||  (lowercaseLocationName == "labyrinth"))
            {
                return false;
            }

            return !RaidHelpers.IsDayInGame();
        }

        protected int GetChanceOfFullDaytimeLobby(Configuration.BotSpawnTypeConfig botSpawnType)
        {
            string locationID = Singleton<GameWorld>.Instance.GetComponent<Components.LocationData>().CurrentLocation.Id.ToLower();

            if (botSpawnType.LobbySizeReduction.ChanceOfFullDaytimeLobby.ContainsKey(locationID))
            {
                return botSpawnType.LobbySizeReduction.ChanceOfFullDaytimeLobby[locationID].ClampPercentage();
            }

            if (botSpawnType.LobbySizeReduction.ChanceOfFullDaytimeLobby.ContainsKey("default"))
            {
                return botSpawnType.LobbySizeReduction.ChanceOfFullDaytimeLobby["default"].ClampPercentage();
            }

            throw new InvalidOperationException("Could not find override for ChanceOfFullLobby for " + locationID);
        }

        protected int GetMinPercentOfFullDaytimeLobby(Configuration.BotSpawnTypeConfig botSpawnType)
        {
            string locationID = Singleton<GameWorld>.Instance.GetComponent<Components.LocationData>().CurrentLocation.Id.ToLower();

            if (botSpawnType.LobbySizeReduction.MinPercentOfFullDaytimeLobby.ContainsKey(locationID))
            {
                return botSpawnType.LobbySizeReduction.MinPercentOfFullDaytimeLobby[locationID].ClampPercentage();
            }

            if (botSpawnType.LobbySizeReduction.MinPercentOfFullDaytimeLobby.ContainsKey("default"))
            {
                return botSpawnType.LobbySizeReduction.MinPercentOfFullDaytimeLobby["default"].ClampPercentage();
            }

            throw new InvalidOperationException("Could not find override for ChanceOfFullLobby for " + locationID);
        }

        protected float GetMinSpawnDistanceFromOtherPlayers(Configuration.BotSpawnTypeConfig botSpawnType)
        {
            string lowercaseLocationName = Singleton<GameWorld>.Instance.GetComponent<LocationData>().CurrentLocation.Name.ToLower();

            if (RaidHelpers.IsBeginningOfRaid() || RaidHelpers.HumanPlayersRecentlySpawned())
            {
                if (lowercaseLocationName == "labyrinth")
                {
                    return botSpawnType.MinDistanceFromPlayersInitialLabyrinth;
                }

                return botSpawnType.MinDistanceFromPlayersInitial;
            }

            if (lowercaseLocationName == "labyrinth")
            {
                return botSpawnType.MinDistanceFromPlayersDuringRaidLabyrinth;
            }

            if (lowercaseLocationName.Contains("factory"))
            {
                return botSpawnType.MinDistanceFromPlayersDuringRaidFactory;
            }

            return botSpawnType.MinDistanceFromPlayersDuringRaid;
        }

        private IEnumerator spawnBotGroups(Models.BotSpawnInfo[] botGroups)
        {
            try
            {
                IsSpawningBots = true;

                // Determine how many PMC's are allowed to spawn
                int allowedSpawns = GetNumberOfBotsAllowedToSpawn();
                List<Models.BotSpawnInfo> botGroupsToSpawn = new List<Models.BotSpawnInfo>();
                for (int i = 0; i < botGroups.Length; i++)
                {
                    if (botGroups[i].HaveAllBotsSpawned)
                    {
                        continue;
                    }

                    // Check if the bot group is allowed to spawn at this time in the raid
                    float raidET = RaidHelpers.GetRaidElapsedSeconds();
                    if ((raidET < botGroups[i].RaidETRangeToSpawn.Min) || (raidET > botGroups[i].RaidETRangeToSpawn.Max))
                    {
                        continue;
                    }

                    // Ensure there won't be too many bots on the map
                    if (botGroupsToSpawn.Sum(g => g.GeneratedBotCount) + botGroups[i].GeneratedBotCount > allowedSpawns)
                    {
                        break;
                    }

                    botGroupsToSpawn.Add(botGroups[i]);
                }

                if (botGroupsToSpawn.Count == 0)
                {
                    yield break;
                }

                if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Trying to spawn " + botGroupsToSpawn.Count + " " + BotTypeName + " group(s)...");
                }

                foreach (Models.BotSpawnInfo botGroup in botGroupsToSpawn)
                {
                    yield return spawnBotGroup(botGroup);
                }

                float timeWhenWarningWillBeShown = Time.time + 3f;
                while (botGroupsToSpawn.Any(g => g.HasSpawnStarted && !g.HaveAllBotsSpawned))
                {
                    if (Time.time > timeWhenWarningWillBeShown)
                    {
                        QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("Still waiting for " + botGroupsToSpawn.Count + " " + BotTypeName + " group(s) to spawn...");
                        timeWhenWarningWillBeShown = Time.time + 3f;
                    }

                    yield return new WaitForSeconds(0.1f);
                }

                if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Trying to spawn " + botGroupsToSpawn.Count + " " + BotTypeName + " group(s)...done.");
                }
            }
            finally
            {
                retrySpawnTimer.Restart();
                IsSpawningBots = false;
            }
        }

        private IEnumerator spawnBotGroup(Models.BotSpawnInfo botGroup)
        {
            if (botGroup.HaveAllBotsSpawned)
            {
                //QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("PMC group has already spawned.");
                yield break;
            }

            if (!CanSpawnAdditionalBots())
            {
                retrySpawnTimer.Restart();
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("Cannot spawn more bots or EFT will not be able to spawn any.");
                yield break;
            }

            Vector3[] spawnPositions = GetSpawnPositionsForBotGroup(botGroup).ToArray();
            if (spawnPositions.Length != botGroup.GeneratedBotCount)
            {
                yield break;
            }

            string spawnPositionText = string.Join(", ", spawnPositions.Select(s => s.ToString()));
            string spawningLogMessage = "Spawning " + BotTypeName + " group at " + spawnPositionText + "...";

            if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo(spawningLogMessage);
            }

            try
            {
                SpawnBots(botGroup, spawnPositions);
                botGroup.StartSpawn();
            }
            catch(Exception e)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(spawningLogMessage + "failed!");
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(e.Message);
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(e.StackTrace);
            }

            yield return null;
        }

        private void SpawnBots(Models.BotSpawnInfo botSpawnInfo, Vector3[] positions)
        {
            BotSpawner botSpawner = Singleton<IBotGame>.Instance.BotsController.BotSpawner;
            IBotCreator ibotCreator = botSpawner._botCreator;

            BotZone closestBotZone = botSpawner.GetClosestZone(positions[0], out float dist);
            foreach (Vector3 position in positions)
            {
                botSpawnInfo.Data.AddPosition(position, GetClosestCorePoint(position).Id);
            }

            Action<BotOwner> setBossAction = (bot) => { this.StartManagedCoroutine(botSpawnInfo.WaitForFollowersAndSetBoss(bot)); };

            ActivateBotMethodsWrapper groupActionsWrapper = new ActivateBotMethodsWrapper(botSpawnInfo, setBossAction);

            Func<BotOwner, BotZone, BotSpawnBossAndGroupParams, BotsGroup> getGroupFunction = groupActionsWrapper.GetGroupAndSetEnemies;
            Action<BotOwner> callback = groupActionsWrapper.CreateBotCallback;

            ibotCreator.ActivateBot(botSpawnInfo.Data, closestBotZone, new BotSpawnBossAndGroupParams(false, false), getGroupFunction, callback, botSpawner.GetCancelToken());
        }

        private static AICorePoint GetClosestCorePoint(Vector3 position)
        {
            GroupPoint groupPoint = Singleton<IBotGame>.Instance.BotsController.CoversData.GetClosest(position);
            return groupPoint.CorePointInGame;
        }

        internal class ActivateBotMethodsWrapper
        {
            private BotsGroup group = null!;
            private Models.BotSpawnInfo botSpawnInfo = null!;
            private Action<BotOwner> setBossAction = null!;
            private readonly Il2CppSystem.Diagnostics.Stopwatch stopWatch = new();

            public ActivateBotMethodsWrapper(Models.BotSpawnInfo _botGroup, Action<BotOwner> _setBossAction)
            {
                botSpawnInfo = _botGroup;
                setBossAction = _setBossAction;
            }

            public BotsGroup GetGroupAndSetEnemies(BotOwner bot, BotZone zone, BotSpawnBossAndGroupParams parameters)
            {
                try
                {
                    if (group == null)
                    {
                        group = BotGroupHelpers.CreateGroup(bot, zone, botSpawnInfo.GeneratedBotCount);
                    }
                }
                catch (Exception e)
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Could not set group for " + bot.GetText());
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(e.Message);
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(e.StackTrace);
                    throw;
                }

                return group;
            }

            public void CreateBotCallback(BotOwner bot)
            {
                try
                {
                    // I have no idea why BSG passes a stopwatch into this call...
                    stopWatch.Start();

                    BotSpawner botSpawner = Singleton<IBotGame>.Instance.BotsController.BotSpawner;
                    botSpawner.ActivateBotCallback(bot, botSpawnInfo.Data, null, false, stopWatch);

                    if (botSpawnInfo.ShouldBotBeBoss(bot))
                    {
                        setBossAction(bot);
                    }
                }
                catch (Exception e)
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Could not finish activation of " + bot.GetText());
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(e.Message);
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(e.StackTrace);
                }

                if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.SpawningAndDying))
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Spawned bot " + bot.GetText());
                }

                botSpawnInfo.AddBotOwner(bot);
            }
        }
    }
}
