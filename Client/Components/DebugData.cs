using Comfort.Common;
using EFT;
using QuestingBots.Controllers;
using QuestingBots.Helpers;
using QuestingBots.Models.DebugGizmos;
using QuestingBots.Models.DebugGizmos.DebugInfo;
using QuestingBots.Models.Questing;
using QuestingBots.Utils;
using QuestingBots.Utils.Benchmarking;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace QuestingBots.Components
{
    public class DebugData : MonoBehaviour
    {
        public DebugData(IntPtr pointer) : base(pointer) { }

        public static List<string> BotFilter = new List<string>();
        private readonly static float markerRadius = 0.5f;

        private List<AbstractDebugGizmo> _gizmos = new List<AbstractDebugGizmo>();
        private readonly Dictionary<int, BotDebugRegistration> _botDebugInfoSources = new();

        private sealed record BotDebugRegistration(IBotDebugInfoSource Source, IBotDebugStaticInfo StaticInfo, BotInfoGizmo InfoGizmo, AbstractDebugGizmo[] Gizmos);

        private int jobAssignmentGizmoCount => _gizmos.Count(gizmo => gizmo is Models.DebugGizmos.JobAssignmentGizmo);

        [Benchmark]
        public void RegisterLocalBot(BotOwner bot)
        {
            if (_botDebugInfoSources.TryGetValue(bot.Id, out var registration))
            {
                if (registration.Source is LocalBotDebugInfoSource local
                    && local.Bot.Pointer == bot.Pointer && local.ProfileId == bot.Profile.Id)
                {
                    return;
                }

                RemoveBotDebugInfo(bot.Id, registration);
            }

            LocalBotDebugInfoSource source = new LocalBotDebugInfoSource(bot);
            RegisterBot_Internal(source, source);

            if (!TryRegisterBotDebugInfo(source))
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Could not register bot debug info for " + bot.GetText());
            }
        }

        private void RegisterBot_Internal(IBotDebugInfoSource source, IBotDebugStaticInfo staticInfo)
        {
            var infoGizmo = new BotInfoGizmo(source);
            AbstractDebugGizmo[] gizmos =
            {
                infoGizmo,
                new BotPathVisualizationGizmo(source, Color.magenta),
                new BotObjectivePositionMarkerGizmo(source, markerRadius),
                new BotPathTargetMarkerGizmo(source, markerRadius),
                new BotPathCurrentCornerMarkerGizmo(source, markerRadius)
            };
            _botDebugInfoSources.Add(source.NetId, new BotDebugRegistration(source, staticInfo, infoGizmo, gizmos));
            _gizmos.AddRange(gizmos);
        }

        internal void UnregisterLocalBot(BotOwner bot)
        {
            if (_botDebugInfoSources.TryGetValue(bot.Id, out var registration)
                && registration.Source is LocalBotDebugInfoSource local && local.Bot.Pointer == bot.Pointer)
            {
                RemoveBotDebugInfo(bot.Id, registration);
            }
        }

        private void RemoveBotDebugInfo(int netId, BotDebugRegistration registration)
        {
            _botDebugInfoSources.Remove(netId);
            if (ManagedSingleton<PlayerData>.Instantiated)
            {
                ManagedSingleton<PlayerData>.Instance.UnregisterBotDebugInfo(netId, registration.StaticInfo);
            }

            foreach (AbstractDebugGizmo gizmo in registration.Gizmos)
            {
                _gizmos.Remove(gizmo);
                gizmo.Dispose();
            }
        }

        private bool TryRegisterBotDebugInfo(IBotDebugStaticInfo data)
        {
            if (!QuestingBots.Utils.ManagedSingleton<PlayerData>.Instantiated)
            {
                return true;
            }

            Player? botPlayer = QuestingBots.Utils.ManagedSingleton<PlayerData>.Instance.GetPlayer(data.NetId);
            if (botPlayer == null)
            {
                return false;
            }

            QuestingBots.Utils.ManagedSingleton<PlayerData>.Instance.RegisterBotDebugInfo(botPlayer, data);
            return true;
        }

        public bool TryUpdateClientBotStaticInfo(IBotDebugStaticInfo data)
        {
            if (_botDebugInfoSources.TryGetValue(data.NetId, out var registration))
            {
                NetworkBotDebugInfoSource? networkBotDebugInfoSource = registration.Source as NetworkBotDebugInfoSource;
                if (networkBotDebugInfoSource == null)
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Cannot update IBotDebugInfoSource using network packet for bot with NetID=" + data.NetId);
                    return false;
                }

                networkBotDebugInfoSource.UpdateStaticBotInfo(data);
                return true;
            }

            if (!TryRegisterBotDebugInfo(data))
            {
                return false;
            }

            var source = new NetworkBotDebugInfoSource(data);
            RegisterBot_Internal(source, data);

            return true;
        }

        public void UpdateClientBotCurrentInfo(IBotDebugCurrentInfo data)
        {
            if (_botDebugInfoSources.TryGetValue(data.NetId, out var registration))
            {
                NetworkBotDebugInfoSource? networkBotDebugInfoSource = registration.Source as NetworkBotDebugInfoSource;
                if (networkBotDebugInfoSource == null)
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Cannot update IBotDebugInfoSource using network packet for bot with NetID=" + data.NetId);
                    return;
                }

                networkBotDebugInfoSource.UpdateCurrentBotInfo(data);
            }
        }

        public void UpdateClientBotQuestingInfo(IBotDebugQuestingInfo data)
        {
            if (_botDebugInfoSources.TryGetValue(data.NetId, out var registration))
            {
                NetworkBotDebugInfoSource? networkBotDebugInfoSource = registration.Source as NetworkBotDebugInfoSource;
                if (networkBotDebugInfoSource == null)
                {
                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Cannot update IBotDebugInfoSource using network packet for bot with NetID=" + data.NetId);
                    return;
                }

                networkBotDebugInfoSource.UpdateQuestingBotInfo(data);
            }
        }

        protected void Awake()
        {
            QuestingBotsPluginConfig.QuestOverlayFontSize.SettingChanged += updateGuiStyles;
            QuestingBotsPluginConfig.BotFilter.SettingChanged += updateBotFilter;

            // Reset to default since filter from previous raid won't matter in the next
            QuestingBotsPluginConfig.BotFilter.BoxedValue = "";

            _gizmos.Add(new PlayerCoordinatesGizmo());
            _gizmos.Add(new GameTimeGizmo());
        }

        protected void OnDestroy()
        {
            QuestingBotsPluginConfig.QuestOverlayFontSize.SettingChanged -= updateGuiStyles;
            QuestingBotsPluginConfig.BotFilter.SettingChanged -= updateBotFilter;
            _gizmos.ForEach(gizmo => gizmo.Dispose());
            _gizmos.Clear();
            _botDebugInfoSources.Clear();
        }

        private static void updateBotFilter(object? sender, EventArgs e) => ValidateBotFilter(QuestingBotsPluginConfig.BotFilter.Value);

        private void updateGuiStyles(object? sender, EventArgs e) => _gizmos.ForEach(gizmo => gizmo.UpdateGUIStyle());

        protected void Update()
        {
            if (!Singleton<GameWorld>.Instantiated)
            {
                return;
            }

            removeUnneededGizmos();

            if (RaidHelpers.IsHostRaid())
            {
                if (Singleton<GameWorld>.Instance.GetComponent<BotQuestBuilder>()?.HaveQuestsBeenBuilt != true)
                {
                    return;
                }

                if (QuestingBotsPluginConfig.ShowQuestInfoOverlays.Value && (jobAssignmentGizmoCount == 0))
                {
                    loadAllPossibleJobAssignments();
                }
            }

            foreach (AbstractDebugGizmo gizmo in _gizmos)
            {
                gizmo.Update();
            }
        }

        protected void OnGUI()
        {
            if ((!Singleton<GameWorld>.Instantiated) || (Camera.main == null))
            {
                return;
            }

            foreach (AbstractDebugGizmo gizmo in _gizmos)
            {
                gizmo.Draw();
            }
        }

        private void removeUnneededGizmos()
        {
            foreach (var (netId, registration) in _botDebugInfoSources)
            {
                if (registration.InfoGizmo.ReadyToDispose())
                {
                    RemoveBotDebugInfo(netId, registration);
                }
            }
        }

        private void loadAllPossibleJobAssignments()
        {
            QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Loading all possible job assignments...");

            IEnumerable<JobAssignment> jobAssignments = BotJobAssignmentController.CreateAllPossibleJobAssignments();

            Vector3 lastPosition = Vector3.positiveInfinity;
            BotQuest lastQuest = null!;
            foreach (JobAssignment jobAssignment in jobAssignments)
            {
                // Ensure the position is valid and isn't the same as the previous step in the quest objective
                Vector3? stepPosition = jobAssignment.Position;
                if (!stepPosition.HasValue || (stepPosition == lastPosition))
                {
                    continue;
                }

                addGizmosForQuestStep(jobAssignment, stepPosition.Value);

                if (lastQuest != jobAssignment.QuestAssignment)
                {
                    IList<Vector3> waypoints = jobAssignment.QuestAssignment.GetWaypointPositions();
                    for (int w = 0; w < waypoints.Count; w++)
                    {
                        addGizmosForQuestWaypoint(jobAssignment, waypoints[w], w + 1);
                    }
                }

                lastPosition = stepPosition.Value;
                lastQuest = jobAssignment.QuestAssignment;
            }

            QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Loading all possible job assignments...done (Created " + jobAssignmentGizmoCount + " markers).");
        }

        private void addGizmosForQuestStep(JobAssignment jobAssignment, Vector3 position)
        {
            string questText = "Quest: " + jobAssignment.QuestAssignment.ToString();
            questText += "\nObjective: " + jobAssignment.QuestObjectiveAssignment.ToString();
            questText += "\nStep: " + jobAssignment.QuestObjectiveStepAssignment.ToString();
            questText += "\nDistance: ";

            _gizmos.Add(new JobAssignmentGizmo(jobAssignment, position, questText, markerRadius, Color.red));
        }

        private void addGizmosForQuestWaypoint(JobAssignment jobAssignment, Vector3 position, int waypointNumber)
        {
            string questText = "Quest: " + jobAssignment.QuestAssignment.ToString();
            questText += "\nWaypoint #" + waypointNumber + ": " + position;
            questText += "\nDistance: ";

            _gizmos.Add(new JobAssignmentGizmo(jobAssignment, position, questText, markerRadius, Color.blue));
        }

        private static void ValidateBotFilter(string configString)
        {
            BotFilter.Clear();
            if (configString.IsNullOrEmpty())
                return;

            string[] bounds = configString.Split(',');
            foreach (var bound in bounds)
            {
                if (int.TryParse(bound, out int _))
                {
                    string botName = "Bot" + bound.Trim();
                    BotFilter.Add(botName);
                    continue;
                }
                //QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("DebugData::ValidateBotFilter Unable to parse bot filters.");
                BotFilter.Clear();
            }
        }
    }
}
