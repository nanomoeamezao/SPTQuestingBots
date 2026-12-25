using QuestingBots.BehaviorExtensions;
using Comfort.Common;
using Diz.Utils;
using EFT;
using EFT.Game.Spawning;
using EFT.Interactive;
using EFT.InventoryLogic;
using EFT.Quests;
using Koenigz.PerfectCulling.EFT;
using QuestingBots.Configuration;
using QuestingBots.Controllers;
using QuestingBots.Helpers;
using QuestingBots.Models.Pathing;
using QuestingBots.Models.Questing;
using QuestingBots.Utils;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace QuestingBots.Components
{
    public class BotQuestBuilder : MonoBehaviour
    {
        public BotQuestBuilder(IntPtr pointer) : base(pointer) { }

        public bool IsBuildingQuests { get; private set; } = false;
        public bool HaveQuestsBeenBuilt { get; private set; } = false;

        private CoroutineExtensions.EnumeratorWithTimeLimit enumeratorWithTimeLimit = new CoroutineExtensions.EnumeratorWithTimeLimit(QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.MaxCalcTimePerFrame);
        private QuestPathFinder questPathFinder = new QuestPathFinder();
        private List<string> zoneIDsInLocation = new List<string>();

        protected void Awake()
        {
            Singleton<GameWorld>.Instance.GetComponent<LocationData>().FindAllInteractiveObjects();
            this.StartManagedCoroutine(LoadAllQuests());
        }

        protected void Update()
        {
            
        }

        public IList<StaticPathData> GetStaticPaths(Vector3 target)
        {
            return questPathFinder.GetStaticPaths(target);
        }

        public void AddVexRushQuest(Vector3 position, float extractionTime)
        {
            string questName = "VEX Rush (" + Time.time + ")";
            Models.Questing.BotQuest? vexRushQuest = createGoToPositionQuest(position, questName, QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.VexRush);
            if (vexRushQuest == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Could not add VEX rush quest");
                return;
            }

            vexRushQuest.MaxRaidET = RaidHelpers.GetRaidElapsedSeconds() + extractionTime;
            BotJobAssignmentController.AddQuest(vexRushQuest);

            if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Added quest: " + questName);
            }
        }

        public void StartAddAirdropChaserQuest(Vector3 airdropPosition, Bounds airdropBounds)
        {
            if (airdropPosition == null)
            {
                throw new ArgumentNullException(nameof(airdropPosition));
            }

            if (!RaidHelpers.HasRaidStarted())
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Airdrop chaser quest cannot be added when the raid is not in-progress");
                return;
            }
            
            this.StartManagedCoroutine(AddAirdropChaserQuest(airdropPosition, airdropBounds));
        }

        private IEnumerator AddAirdropChaserQuest(Vector3 airdropPosition, Bounds airdropBounds)
        {
            Models.Questing.BotQuest? airdopChaserQuest = null;
            Vector3 airdropQuestPosition = Vector3.negativeInfinity;

            bool invalidQuestPosition = true;
            int attempts = 0;
            while (invalidQuestPosition && (attempts < 3))
            {
                // Need to wait at least one frame for the NavMeshObstacle to take effect
                yield return null;

                airdopChaserQuest = createGoToPositionQuest(airdropPosition, "Airdrop Chaser", QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.AirdropChaser);
                if (airdopChaserQuest == null)
                {
                    break;
                }

                airdropQuestPosition = airdopChaserQuest.GetValidObjectives().First().GetFirstStepPosition() ?? Vector3.negativeInfinity;
                invalidQuestPosition = airdropBounds.Contains(airdropQuestPosition);
                if (invalidQuestPosition)
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("Airdrop quest position is inside of the airdop CollisionCollider. Trying again...");
                }

                attempts++;
            }

            if (invalidQuestPosition || (airdopChaserQuest == null))
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Could not add quest for the most recent airdop");
                yield break;
            }

            airdopChaserQuest.MaxRaidET = RaidHelpers.GetRaidElapsedSeconds() + QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.AirdropBotInterestTime;
            BotJobAssignmentController.AddQuest(airdopChaserQuest);

            if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo($"Added quest for the most recent airdop at {airdropPosition} with its objective position at {airdropQuestPosition}");
            }
        }

        private IEnumerator LoadAllQuests()
        {
            IsBuildingQuests = true;

            try
            {
                if (!TarkovApplication.Exist(out TarkovApplication tarkovApplication))
                {
                    throw new InvalidOperationException("Could not retrieve TarkovApplication");
                }

                yield return LoadEftQuests();

                // Check which quests are currently active for the player
                IEftSession session = tarkovApplication.GetClientBackEndSession();
                QuestStatusData[] activeQuestsForPlayer = session.Profile.QuestsData
                    .Where(q => q.Status == EFT.Quests.EQuestStatus.Started || q.Status == EFT.Quests.EQuestStatus.AvailableForFinish || q.Status == EFT.Quests.EQuestStatus.Success)
                    .ToArray();

                //string activeQuestNames = string.Join(", ", activeQuests.Select(q => q.Template.Name + " (" + q.Template.Id + ")"));
                //QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("There are " + activeQuests.Length + " active quests for the current player: " + activeQuestNames);

                IEnumerable<QuestStatusData> activeQuestsForPlayerWithNullTemplates = activeQuestsForPlayer.Where(q => q.Template == null);
                if (activeQuestsForPlayerWithNullTemplates.Any())
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("The following quest ID's have null templates: " + string.Join(", ", activeQuestsForPlayerWithNullTemplates.Select(q => q.Id)));
                }

                // Process each of the quests created by an EFT quest template
                yield return BotJobAssignmentController.ProcessAllQuests(LoadQuest, activeQuestsForPlayer);

                if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Searching for EFT quest locations...");
                }

                // Create quest objectives for all matching trigger colliders found in the map
                enumeratorWithTimeLimit.Reset();
                IEnumerable<TriggerWithId> allTriggers = FindObjectsOfType<TriggerWithId>();
                yield return enumeratorWithTimeLimit.Run(allTriggers, ProcessTrigger);

                // Create quest objectives for all matching quest items found in the map
                //IEnumerable<LootItem> allLoot = FindObjectsOfType<LootItem>(); <-- this does not work for inactive quest items!
                IEnumerable<LootItem> allItems = Singleton<GameWorld>.Instance.LootItems.Where(i => i.Item != null).DistinctBy(i => i.TemplateId);
                yield return BotJobAssignmentController.ProcessAllQuests(QuestHelpers.LocateQuestItems, allItems);

                if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Searching for EFT quest locations...done.");
                }

                // Create a quest where the bots wanders to various spawn points around the map. This was implemented as a stop-gap for maps with few other quests.
                LocationData locationData = Singleton<GameWorld>.Instance.GetComponent<Components.LocationData>();
                SpawnPointParams[] allSpawnPoints = locationData.CurrentLocation.SpawnPointParams;

                AddSpawnPointWanderQuest(allSpawnPoints);
                AddSpawnRushQuests();
                AddBossHunterQuests(allSpawnPoints);
                LoadCustomQuests();

                BotJobAssignmentController.RemoveBlacklistedQuestObjectives(locationData.CurrentLocation.Id);

                // Update all other settings for EFT quests
                yield return BotJobAssignmentController.ProcessAllQuests(updateEFTQuestObjectives);

                yield return BotJobAssignmentController.ProcessAllQuests(locationData.TrackRequiredSwitches);

                HaveQuestsBeenBuilt = true;

                if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Finished loading quest data.");
                }

                this.StartManagedCoroutine(questPathFinder.FindStaticPathsForAllQuests());
            }
            finally
            {
                IsBuildingQuests = false;
            }
        }

        private void AddSpawnPointWanderQuest(IEnumerable<SpawnPointParams> allSpawnPoints)
        {
            var settings = ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.SpawnPointWander;
            if (settings.Desirability <= 0) return;
            var spawnPointQuest = createSpawnPointQuest(allSpawnPoints, "Spawn Point Wander", settings);
            if (spawnPointQuest == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Could not add quest for going to random spawn points");
                return;
            }

            BotJobAssignmentController.AddQuest(spawnPointQuest);
        }

        private void AddSpawnRushQuests()
        {
            LocationData locationData = Singleton<GameWorld>.Instance.GetComponent<LocationData>();
            if (locationData.CurrentRaidSettings == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Could not get raid settings. Cannot create spawn rush quests.");
                return;
            }

            if (locationData.CurrentLocation.Name.ToLower() == "labyrinth")
            {
                if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Spawn rush quests cannot be added on Labyrinth");
                }

                return;
            }

            Player[] humanPlayers = QuestingBots.Utils.ManagedSingleton<PlayerData>.Instance.GetAllAliveHumanPlayers().ToArray();
            foreach (Player humanPlayer in humanPlayers)
            {
                SpawnPointParams? playerSpawnPoint = locationData.GetNearestSpawnPoint(humanPlayer.Position);
                if (playerSpawnPoint == null)
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Cannot find nearby spawn point to add quest for rushing " + humanPlayer.GetCorrectedNickname());
                    continue;
                }

                // Create a quest where initial PMC's can run to your spawn point (not directly to you).
                string questName = "Spawn Rush (" + humanPlayer.GetCorrectedNickname() + ")";
                var spawnRushQuest = createGoToPositionQuest(playerSpawnPoint.Position, questName, ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.SpawnRush);
                if (spawnRushQuest == null)
                {
                    continue;
                }

                if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Adding quest for rushing " + humanPlayer.GetCorrectedNickname() + "'s spawn point");
                }

                BotJobAssignmentController.AddQuest(spawnRushQuest);

                if ((locationData.CurrentRaidSettings.PlayersSpawnPlace == EPlayersSpawnPlace.SamePlace) && (humanPlayers.Length > 1))
                {
                    if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                    {
                        QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Only one spawn-rush quest will be added because all players are spawning together");
                    }

                    break;
                }
            }
        }

        private void AddBossHunterQuests(IEnumerable<SpawnPointParams> allSpawnPoints)
        {
            // Create a quest for PMC's to go to boss spawn locations early in the raid to hunt them
            Dictionary<string, List<string>> bossSpawnZones = getBossSpawnZones();
            foreach (string boss in bossSpawnZones.Keys)
            {
                IEnumerable<SpawnPointParams> possibleBossSpawnPoints = allSpawnPoints.Where(s => bossSpawnZones[boss].Contains(s.BotZoneName ?? ""));
                var bossHunterQuest = createSpawnPointQuest(possibleBossSpawnPoints, "Boss Hunter (" + boss + ")", QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.BossHunter);
                if (bossHunterQuest != null)
                {
                    if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                    {
                        QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Adding quest for hunting boss " + boss + "...");
                    }

                    BotJobAssignmentController.AddQuest(bossHunterQuest);
                }
            }
        }

        private IEnumerator LoadEftQuests()
        {
            if (BotJobAssignmentController.QuestCount > 0)
            {
                yield break;
            }

            List<BotQuest> eftQuests = new List<BotQuest>();
            foreach (SptRawQuestClass questTemplate in QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.EftQuestTemplates)
            {
                eftQuests.Add(new BotQuest(questTemplate));
            }

            yield return enumeratorWithTimeLimit.Run(eftQuests, ProcessEftQuest);
        }

        private void ProcessEftQuest(BotQuest quest)
        {
            if (quest.Template == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(quest.ToString() + " is not an EFT quest");
                return;
            }

            quest.ApplyQuestSettingsFromConfig(QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.EFTQuests);
            quest.PMCsOnly = true;

            if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.EftQuestSettings.ContainsKey(quest.Template.Id))
            {
                if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Applying override settings for quest " + quest.GetName() + "...");
                }

                // Need to be able to override private properties
                BindingFlags overrideBindingFlags = Models.JSONObject<Models.Questing.BotQuest>.DefaultPropertySearchBindingFlags | System.Reflection.BindingFlags.NonPublic;

                quest.UpdateJSONProperties(QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.EftQuestSettings[quest.Template.Id], overrideBindingFlags);
            }

            BotJobAssignmentController.AddQuest(quest);
        }

        private void LoadCustomQuests()
        {
            var map = Singleton<GameWorld>.Instance.GetComponent<LocationData>();
            string mapId = map.CurrentLocation.Id;
            var logger = ManagedSingleton<LoggingUtil>.Instance;
            int selectable = 0;
            int accepted = 0;
            int excluded = 0;
            foreach (BotQuest quest in ManagedSingleton<ConfigUtil>.Instance.GetCustomQuests(mapId, map))
            {
                int objectiveNum = 0;
                int acceptedForQuest = 0;
                foreach (BotQuestObjective objective in quest.AllObjectives)
                {
                    objectiveNum++;
                    objective.SetName($"{quest.GetName()}: Objective #{objectiveNum}");
                    if (objective.StepCount == 0)
                    {
                        logger.LogError($"{mapId}: {objective} unexpectedly has no steps");
                    }
                    else if (!objective.TryFindAllInteractiveObjects())
                    {
                        logger.LogError($"{mapId}: excluded {objective} because a required interactive object could not be resolved");
                    }
                    else if (objective.FindFirstUnsnappableStep() is { } failedStep)
                    {
                        logger.LogWarning($"{mapId}: excluded {objective}. No NavMesh point near {failedStep.SerializablePosition?.ToString() ?? "the undefined step position"}");
                    }
                    else
                    {
                        acceptedForQuest++;
                        continue;
                    }

                    excluded++;
                    if (!quest.TryRemoveObjective(objective))
                    {
                        logger.LogError($"{mapId}: could not remove excluded objective {objective}");
                        objective.DeleteAllSteps();
                    }
                }

                if (acceptedForQuest == 0)
                {
                    continue;
                }

                BotJobAssignmentController.AddQuest(quest);
                selectable++;
                accepted += acceptedForQuest;
            }

            string counts = $"{accepted} accepted and {excluded} excluded objectives during raid validation";
            if (selectable == 0)
            {
                logger.LogWarning($"{mapId}: no usable Standard or Custom quests. {counts}.");
            }
            else
            {
                logger.LogInfo($"{mapId}: loaded {selectable} Standard and Custom quests with {counts}.");
            }
        }

        private void LoadQuest(Models.Questing.BotQuest quest, IEnumerable<QuestStatusData> activeQuestsForPlayer)
        {
            quest.MaxBots = QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.EFTQuests.MaxBotsPerQuest;

            // Enumerate all zones used by the quest (in any of its objectives)
            IEnumerable<string> zoneIDs = quest.GetAllZoneIDs();

            //QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Zone ID's for quest \"" + quest.Name + "\": " + string.Join(",", zoneIDs));
            foreach (string zoneID in zoneIDs)
            {
                // Check if an objective has already been added for the item. This is to prevent duplicate objectives from being added for
                // some EFT quests. 
                if (quest.GetObjectiveForZoneID(zoneID) != null)
                {
                    continue;
                }

                // Add a new objective for the zone
                BotQuestZoneObjective objective = new BotQuestZoneObjective(zoneID);
                quest.AddObjective(objective);
            }

            // Calculate the minimum and maximum player levels allowed for selecting the quest
            QuestMinLevelFinder questMinLevelFinder = new QuestMinLevelFinder(quest);
            quest.MinLevel = questMinLevelFinder.FindMinLevel();

            double levelRange = QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.EFTQuests.LevelRange.InterpolateForFirstCol(quest.MinLevel);
            quest.MaxLevel = quest.MinLevel + (int)Math.Ceiling(levelRange);

            if (quest.Template == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("Quest " + quest.GetName() + " has a null template");
            }

            quest.IsActiveForPlayer = activeQuestsForPlayer.Any(q => q.Template?.Id.ToString() == quest.Template?.Id);
            /*if (quest.IsActiveForPlayer)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Quest " + quest.Name + " is currently active for the player");
            }*/

            //QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Level range for quest \"" + quest.Name + " (" + quest.Template.Id + ")\": " + quest.MinLevel + "-" + quest.MaxLevel);
        }

        private void ProcessTrigger(TriggerWithId trigger)
        {
            // Skip zones that have already been processed
            if (zoneIDsInLocation.Contains(trigger.Id))
            {
                return;
            }

            // Ensure there is a collider for the trigger
            Collider triggerCollider = trigger.gameObject.GetComponent<Collider>();
            if (triggerCollider == null)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Trigger " + trigger.Id + " has no collider");
                return;
            }

            // Find all quests that have objectives using this trigger
            BotQuest[] matchingQuests = BotJobAssignmentController.FindQuestsWithZone(trigger.Id);
            if (matchingQuests.Length == 0)
            {
                //QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("No matching quests for trigger " + trigger.Id);
                return;
            }

            // Find a suitable NavMesh point within the collider
            Vector3? navMeshTargetPoint = findNavMeshPointForCollider(triggerCollider, trigger.Id);
            if (!navMeshTargetPoint.HasValue)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Cannot find NavMesh point for trigger " + trigger.Id);
                return;
            }

            // Add a step with the NavMesh position to corresponding objectives in every quest using this zone
            foreach (BotQuest quest in matchingQuests)
            {
                if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogDebug("Found trigger " + trigger.Id + " for quest: " + quest.GetName());
                }

                BotQuestObjective objective = quest.GetObjectiveForZoneID(trigger.Id);
                objective.AddStep(new BotQuestObjectiveStep(navMeshTargetPoint.Value));

                float? plantTime = quest.FindPlantTime(trigger.Id);
                if (plantTime.HasValue)
                {
                    if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                    {
                        QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogDebug("Found trigger " + trigger.Id + " for quest: " + quest.GetName() + " - Adding plant time: " + plantTime.Value + "s");
                    }

                    Configuration.MinMaxConfig plantTimeMinMax = new Configuration.MinMaxConfig(plantTime.Value, plantTime.Value);
                    objective.AddStep(new BotQuestObjectiveStep(navMeshTargetPoint.Value, QuestAction.PlantItem, plantTimeMinMax));
                    objective.LootAfterCompletingSetting = LootAfterCompleting.Inhibit;
                }

                float? beaconTime = quest.FindBeaconTime(trigger.Id);
                if (beaconTime.HasValue)
                {
                    if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                    {
                        QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogDebug("Found trigger " + trigger.Id + " for quest: " + quest.GetName() + " - Adding beacon time: " + beaconTime.Value + "s");
                    }

                    objective.SetFirstWaitTimeAfterCompleting(beaconTime.Value);
                }

                if ((quest.Template != null) && (quest.Template.QuestType == QuestTemplate.EQuestType.Elimination))
                {
                    float searchTime = QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.EliminationQuestSearchTime;

                    if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                    {
                        QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogDebug("Found trigger " + trigger.Id + " for quest: " + quest.GetName() + " - Adding elimination search time: " + searchTime + "s");
                    }

                    objective.SetFirstWaitTimeAfterCompleting(searchTime);
                }

                zoneIDsInLocation.Add(trigger.Id);
            }

            if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Debug.Enabled && QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Debug.ShowZoneOutlines)
            {
                Vector3[] triggerColliderBounds = DebugHelpers.GetBoundingBoxPoints(triggerCollider.bounds);
                Models.Pathing.PathVisualizationData triggerBoundingBox = new Models.Pathing.PathVisualizationData("Trigger_" + trigger.Id, triggerColliderBounds, Color.cyan);
                Singleton<GameWorld>.Instance.GetComponent<PathRenderer>().AddOrUpdatePath(triggerBoundingBox);

                Vector3[] triggerTargetPoint = DebugHelpers.GetSpherePoints(navMeshTargetPoint.Value, 0.5f, 10);
                Models.Pathing.PathVisualizationData triggerTargetPosSphere = new Models.Pathing.PathVisualizationData("TriggerTargetPos_" + trigger.Id, triggerTargetPoint, Color.cyan);
                Singleton<GameWorld>.Instance.GetComponent<PathRenderer>().AddOrUpdatePath(triggerTargetPosSphere);
            }
        }

        private Vector3? findNavMeshPointForCollider(Collider collider, string zoneName)
        {
            // Check if a specific position should be used for bots to get the item
            if ((QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.ZoneAndItemPositions?.ContainsKey(zoneName) == true) && (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.ZoneAndItemPositions[zoneName].Position != null))
            {
                Vector3 overridePosition = QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.ZoneAndItemPositions[zoneName].Position.ToUnityVector3();

                if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Using override position for " + zoneName);
                }

                return overridePosition;
            }

            bool UseNavMeshTestPoints = true;
            Vector3 targetPosition = collider.bounds.center;
            float maxSearchDistance = QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.QuestGeneration.NavMeshSearchDistanceZone;

            if (UseNavMeshTestPoints && ((collider.bounds.size.x * collider.bounds.size.y * collider.bounds.size.z) > Math.Pow(maxSearchDistance, 3)))
            {
                float maxDensity = 0.2f;
                float density = (float)Math.Min(maxDensity, 5 / collider.bounds.extents.magnitude);

                // Generate a 3D grid of test points in the collider's bounds and check which points are on the NavMesh
                IEnumerable<Vector3> navMeshTestPoints = collider.bounds.GetNavMeshTestPoints(0.25f, density);
                IList<Vector3> navMeshPoints = navMeshTestPoints.FindPointsOnNavMesh(maxSearchDistance);

                //QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Generated " + navMeshTestPoints.Count() + " test points for " + zoneName + " (" + (collider.bounds.size.x * collider.bounds.size.y * collider.bounds.size.z) + " m3) and found " + navMeshPoints.Count + " on the NavMesh");

                if (navMeshPoints.Count > 0)
                {
                    return navMeshPoints.OrderBy(p => getPointCostForCollider(collider, p)).First();
                }
            }

            // This is the old algorithm and should only be used for troubleshooting
            if (!UseNavMeshTestPoints)
            {
                // Set the target location to be in the center of the collider. If the collider is very large (i.e. for an entire building), set the
                // target location to be just above the floor.
                if (collider.bounds.extents.y > 1.5f)
                {
                    targetPosition.y = collider.bounds.min.y + 0.75f;

                    if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestGeneration))
                    {
                        QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Adjusting position for zone " + zoneName + " to " + targetPosition.ToString());
                    }
                }

                // Determine how far to search for a valid NavMesh position from the target location. If the collider (zone) is very large, expand the search range.
                maxSearchDistance *= (collider.bounds.size.x * collider.bounds.size.y * collider.bounds.size.z) > 20 ? 2 : 1;
            }

            Vector3? navMeshTargetPoint = Singleton<GameWorld>.Instance.GetComponent<LocationData>().FindNearestNavMeshPosition(targetPosition, maxSearchDistance);
            return navMeshTargetPoint;
        }

        private static float getPointCostForCollider(Collider collider, Vector3 point)
        {
            // Initialize the cost as the distance from the center of the collider
            float cost = Vector3.Distance(collider.bounds.center, point);

            // Add an additional penalty if the point's elevation deviates from the center. The penalty should be higher if the point is
            // above the center of the collider.
            float heightFromCenter = point.y - collider.bounds.center.y;
            float heightPenaltyFactor = heightFromCenter > 0 ? 10 : 3;
            cost += Math.Abs(heightFromCenter) * heightPenaltyFactor;

            // Add an additional penalty if the selected NavMesh point isn't within the collder bounds
            if (!collider.bounds.Contains(point))
            {
                Vector3 closestPoint = collider.ClosestPointOnBounds(point);
                cost += Vector3.Distance(point, closestPoint) * 50;
            }

            return cost;
        }

        private void updateEFTQuestObjectives(Models.Questing.BotQuest quest)
        {
            if (!quest.IsEFTQuest)
            {
                return;
            }

            float nearbyObjectiveDistance = QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.EFTQuests.MatchLootingBehaviorDistance;
            foreach (BotQuestObjective objective in quest.AllObjectives)
            {
                foreach (BotQuestObjectiveStep step in objective.AllSteps)
                {
                    step.ChanceOfHavingKey = QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.EFTQuests.ChanceOfHavingKeys;
                }

                if (objective.LootAfterCompletingSetting == LootAfterCompleting.Inhibit)
                {
                    continue;
                }

                Vector3? objectivePosition = objective.GetFirstStepPosition();
                if (!objectivePosition.HasValue)
                {
                    continue;
                }

                // Find all nearby quest objectives that are not from EFT quests
                BotQuestObjective[] nearbyObjectives = BotJobAssignmentController.GetQuestObjectivesNearPosition(objectivePosition.Value, nearbyObjectiveDistance, false)
                    .ToArray();

                // Match the looting behavior of the nearby objectives
                if (!nearbyObjectives.Any() || nearbyObjectives.All(o => o.LootAfterCompletingSetting == LootAfterCompleting.Inhibit))
                {
                    objective.LootAfterCompletingSetting = LootAfterCompleting.Inhibit;
                    //QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Preventing looting after completing EFT quest objective " + objective.ToString() + " for quest " + quest.ToString());
                }
            }
        }

        private Models.Questing.BotQuest? createGoToPositionQuest(Vector3 position, string questName, QuestSettingsConfig settings)
        {
            if (questName == null)
            {
                throw new ArgumentNullException(nameof(questName));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            // Ensure there is a valid NavMesh position nearby
            Vector3? navMeshPosition = Singleton<GameWorld>.Instance.GetComponent<LocationData>().FindNearestNavMeshPosition(position, QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.QuestGeneration.NavMeshSearchDistanceSpawn);
            if (!navMeshPosition.HasValue)
            {
                ManagedSingleton<LoggingUtil>.Instance.LogWarning($"Skipping {questName}, no NavMesh position near {position}");
                return null;
            }

            Models.Questing.BotQuest quest = new Models.Questing.BotQuest(questName);
            quest.ApplyQuestSettingsFromConfig(settings);

            Models.Questing.BotQuestObjective objective = new Models.Questing.BotQuestObjective(navMeshPosition.Value);
            objective.ApplyQuestSettingsFromConfig(settings);
            objective.SetName(quest.GetName() + ": Objective #1");
            quest.AddObjective(objective);

            return quest;
        }

        private Models.Questing.BotQuest? createSpawnPointQuest(IEnumerable<SpawnPointParams> spawnPoints, string questName, QuestSettingsConfig settings, ESpawnCategoryMask spawnTypes = ESpawnCategoryMask.All)
        {
            if (spawnPoints == null)
            {
                throw new ArgumentNullException(nameof(spawnPoints));
            }

            if (questName == null)
            {
                throw new ArgumentNullException(nameof(questName));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            // Ensure the map has spawn points matching the specified criteria
            IEnumerable<SpawnPointParams> eligibleSpawnPoints = spawnPoints.Where(s => s.Categories.Any(spawnTypes));
            if (!eligibleSpawnPoints.Any())
            {
                return null!;
            }

            Models.Questing.BotQuest quest = new Models.Questing.BotQuest(questName);
            quest.ApplyQuestSettingsFromConfig(settings);

            int objNum = 1;
            foreach (SpawnPointParams spawnPoint in eligibleSpawnPoints)
            {
                // Ensure the spawn point has a valid nearby NavMesh position
                Vector3? navMeshPosition = Singleton<GameWorld>.Instance.GetComponent<LocationData>().FindNearestNavMeshPosition(spawnPoint.Position, QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.QuestGeneration.NavMeshSearchDistanceSpawn);
                if (!navMeshPosition.HasValue)
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("Cannot find NavMesh position for spawn point " + spawnPoint.Position.ToUnityVector3().ToString());
                    continue;
                }

                Models.Questing.BotQuestSpawnPointObjective objective = new Models.Questing.BotQuestSpawnPointObjective(spawnPoint, navMeshPosition.Value);
                objective.ApplyQuestSettingsFromConfig(settings);
                objective.SetName(quest.GetName() + ": Objective #" + objNum);
                quest.AddObjective(objective);

                objNum++;
            }

            return objNum > 1 ? quest : null;
        }

        private Dictionary<string, List<string>> getBossSpawnZones()
        {
            Dictionary<string, List<string>> bossZones = new Dictionary<string, List<string>>();
            foreach (BossLocationSpawn bossLocationSpawn in Singleton<GameWorld>.Instance.GetComponent<LocationData>().CurrentLocation.BossLocationSpawn)
            {
                if (QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.BotQuests.BlacklistedBossHunterBosses.Contains(bossLocationSpawn.BossName))
                {
                    continue;
                }

                if (!bossZones.ContainsKey(bossLocationSpawn.BossName))
                {
                    bossZones.Add(bossLocationSpawn.BossName, new List<string>());
                }

                List<string> zoneNames = bossLocationSpawn.BossZone.Split(',').ToList();
                foreach (string zoneName in zoneNames)
                {
                    if (!bossZones[bossLocationSpawn.BossName].Contains(zoneName))
                    {
                        bossZones[bossLocationSpawn.BossName].Add(zoneName);
                    }
                }
            }

            return bossZones;
        }
    }
}
