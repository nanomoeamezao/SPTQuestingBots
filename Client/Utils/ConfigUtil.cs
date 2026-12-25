extern alias GameJson;

using EFT.Quests;
using Il2CppInterop.Runtime;
using Newtonsoft.Json.Linq;
using Comfort.Common;
using EFT;
using Newtonsoft.Json;
using QuestingBots.Configuration;
using QuestingBots.Helpers;
using QuestingBots.Models.Questing;
using SPTushonka.Common.Http;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace QuestingBots.Utils
{
    internal class ConfigUtil
    {
        private Configuration.ModConfig? _currentConfig;
        public Configuration.ModConfig CurrentConfig
        {
            get
            {
                if (_currentConfig == null)
                {
                    _currentConfig = GetConfig();
                }

                return _currentConfig!;
            }
        }

        private double _currentUsecChance = float.NaN;
        public double CurrentUSECChance
        {
            get
            {
                if (double.IsNaN(_currentUsecChance))
                {
                    _currentUsecChance = GetUSECChance();
                }

                return _currentUsecChance;
            }
        }

        private Dictionary<string, Configuration.ScavRaidSettingsConfig>? _scavRaidSettings = null;
        public Dictionary<string, Configuration.ScavRaidSettingsConfig> ScavRaidSettings
        {
            get
            {
                if (_scavRaidSettings == null)
                {
                    _scavRaidSettings = GetScavRaidSettings();
                }

                return _scavRaidSettings;
            }
        }

        private SptRawQuestClass[]? _eftQuestTemplates = null;
        public SptRawQuestClass[] EftQuestTemplates
        {
            get
            {
                if (_eftQuestTemplates == null)
                {
                    _eftQuestTemplates = GetAllQuestTemplates();
                }

                return _eftQuestTemplates;
            }
        }

        private Dictionary<string, Dictionary<string, object>>? _eftQuestSettings = null;
        public Dictionary<string, Dictionary<string, object>> EftQuestSettings
        {
            get
            {
                if (_eftQuestSettings == null)
                {
                    _eftQuestSettings = GetEFTQuestSettings();
                }

                return _eftQuestSettings;
            }
        }

        private Dictionary<string, ZoneAndItemPositionInfoConfig>? _zoneAndItemPositions = null;
        public Dictionary<string, ZoneAndItemPositionInfoConfig> ZoneAndItemPositions
        {
            get
            {
                if (_zoneAndItemPositions == null)
                {
                    _zoneAndItemPositions = GetZoneAndItemPositions();
                }

                return _zoneAndItemPositions;
            }
        }

        private HashSet<string>? _carExtractNames;
        public HashSet<string> CarExtractNames
        {
            get
            {
                if (_carExtractNames == null)
                {
                    _carExtractNames = GetCarExtractNames();
                }

                return _carExtractNames!;
            }
        }

        public ConfigUtil() { }

        private Configuration.ModConfig GetConfig()
        {
            string routeName = SharedRouterHelpers.GetRoutePath("GetConfig");
            string errorMessage = "!!!!! Cannot retrieve config.json data from the server. The mod will not work properly! !!!!!";
            string json = GetJson(routeName, errorMessage);

            if (!TryDeserializeObject(json, errorMessage, out Configuration.ModConfig _config))
            {
                return null!;
            }

            return _config;
        }

        private float? minimumSurvivalSeconds;

        public float MinimumSurvivalSeconds => minimumSurvivalSeconds ??= GetMinimumSurvivalSeconds();

        private float GetMinimumSurvivalSeconds()
        {
            string route = SharedRouterHelpers.GetRoutePath("GetRaidTiming");
            const string error = "Cannot retrieve the minimum survival time from the Questing Bots server";
            string json = GetJson(route, error);
            if (!TryDeserializeObject(json, error, out Configuration.ServerResponses.ServerResponse response) ||
                !float.TryParse(response.Data?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float seconds) ||
                !float.IsFinite(seconds) || seconds < 0)
            {
                throw new InvalidOperationException(error);
            }
            return seconds;
        }

        private double GetUSECChance()
        {
            string routeName = SharedRouterHelpers.GetRoutePath("GetUSECChance");
            string errorMessage = "Cannot retrieve chance to make PMCs USECs.";
            string json = GetJson(routeName, errorMessage);

            TryDeserializeObject(json, errorMessage, out Configuration.ServerResponses.ServerResponse _usecChanceResponse);
            double userChance = double.Parse(_usecChanceResponse.Data.ToString());

            return userChance;
        }

        private Dictionary<string, Configuration.ScavRaidSettingsConfig> GetScavRaidSettings()
        {
            string routeName = SharedRouterHelpers.GetRoutePath("GetScavRaidSettings");
            string errorMessage = "Cannot read scav-raid settings.";
            string json = GetJson(routeName, errorMessage);

            TryDeserializeObject(json, errorMessage, out Dictionary<string, Configuration.ScavRaidSettingsConfig> _response);
            return _response;
        }

        public SptRawQuestClass[] GetAllQuestTemplates()
        {
            string routeName = SharedRouterHelpers.GetRoutePath("GetAllQuestTemplates");
            string errorMessage = "Cannot read quest templates.";
            string json = GetJson(routeName, errorMessage);

            if (!TryDeserializeObject(json, errorMessage, out JObject[] templates))
            {
                return Array.Empty<SptRawQuestClass>();
            }

            var result = new List<SptRawQuestClass>();
            foreach (var template in templates)
            {
                string? id = template.Value<string>("_id");
                try
                {
                    QuestDefinitionValidator.NormalizeEftZones(template);
                    var parsed = GameJson::Newtonsoft.Json.JsonConvert
                        .DeserializeObject(template.ToString(Formatting.None), Il2CppType.Of<QuestTemplate>(), EftJsonConverters.SerializerSettings)
                        .Cast<QuestTemplate>();
                    result.Add(new SptRawQuestClass(parsed, template.Value<string>("QuestName") ?? id ?? string.Empty));
                }
                catch (Exception exception)
                {
                    ManagedSingleton<LoggingUtil>.Instance.LogError($"Could not load EFT quest {id}: {exception.Message}");
                }
            }
            return result.ToArray();
        }

        public Dictionary<string, Dictionary<string, object>> GetEFTQuestSettings()
        {
            string routeName = SharedRouterHelpers.GetRoutePath("GetEFTQuestSettings");
            string errorMessage = "Cannot retrieve EFT quest settings.";
            string json = GetJson(routeName, errorMessage);

            TryDeserializeObject(json, errorMessage, out Dictionary<string, Dictionary<string, object>> _settings);
            return _settings;
        }

        public Dictionary<string, ZoneAndItemPositionInfoConfig> GetZoneAndItemPositions()
        {
            string routeName = SharedRouterHelpers.GetRoutePath("GetZoneAndItemQuestPositions");
            string errorMessage = "Cannot retrieve positions for quest zones and items.";
            string json = GetJson(routeName, errorMessage);

            TryDeserializeObject(json, errorMessage, out Dictionary<string, ZoneAndItemPositionInfoConfig> _positions);
            return _positions;
        }

        private HashSet<string> GetCarExtractNames()
        {
            string routeName = SharedRouterHelpers.GetRoutePath("GetCarExtractNames");
            string errorMessage = "Cannot names of car extracts";
            string json = GetJson(routeName, errorMessage);

            TryDeserializeObject(json, errorMessage, out HashSet<string> carExtractNames);
            return carExtractNames;
        }

        private static readonly string[] QuestFolders = { "Standard", "Custom" };

        public IEnumerable<string> GetQuestMapIds()
        {
            return QuestFolders
                .Select(folder => Path.Combine(LoggingUtil.PluginDirectory, "Quests", folder))
                .Where(Directory.Exists)
                .SelectMany(directory => Directory.EnumerateFiles(directory, "*.json"))
                .Select(filename => Path.GetFileNameWithoutExtension(filename))
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        public IEnumerable<BotQuest> GetCustomQuests(string locationID, Components.LocationData? map = null)
        {
            var logger = ManagedSingleton<LoggingUtil>.Instance;
            if (string.IsNullOrWhiteSpace(locationID) || Path.GetFileName(locationID) != locationID)
            {
                yield break;
            }

            foreach (string folder in QuestFolders)
            {
                string filename = Path.Combine(LoggingUtil.PluginDirectory, "Quests", folder, locationID + ".json");
                if (!File.Exists(filename))
                {
                    continue;
                }

                JArray accepted;
                try
                {
                    accepted = QuestDefinitionValidator.Filter(locationID, File.ReadAllText(filename),
                        map == null ? null : id => map.FindSwitch(id) != null,
                        map == null ? null : id => map.FindWorldInteractiveObjectsByID(id) != null,
                        logger.LogWarning);
                }
                catch (Exception exception)
                {
                    logger.LogError($"Cannot read {folder} quests for {locationID}: {exception.Message}");
                    continue;
                }

                foreach (var definition in accepted)
                {
                    BotQuest? quest = null;
                    try
                    {
                        quest = definition.ToObject<BotQuest>();
                    }
                    catch (JsonException exception)
                    {
                        logger.LogError($"Cannot read {locationID} quest {definition["name"]}: {exception.Message}");
                    }

                    if (quest != null)
                    {
                        yield return quest;
                    }
                }
            }
        }

        private string GetJson(string endpoint, string errorMessage)
        {
            string json = null!;
            Exception lastException = null!;

            // Sometimes server requests fail, and nobody knows why. If this happens, retry a few times.
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    json = RequestHandler.GetJson(endpoint);
                }
                catch (Exception e)
                {
                    lastException = e;

                    QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("Could not get data for " + endpoint);
                }

                if (json != null)
                {
                    break;
                }

                Thread.Sleep(100);
            }

            if (json == null)
            {
                if (lastException != null) ManagedSingleton<LoggingUtil>.Instance.LogError(lastException.ToString());
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogErrorToServerConsole(errorMessage);
            }

            return json!;
        }

        private bool TryDeserializeObject<T>(string json, string errorMessage, out T obj)
        {
            try
            {
                if (string.IsNullOrEmpty(json))
                {
                    throw new InvalidCastException("Could deserialize an empty string to an object of type " + typeof(T).FullName);
                }

                // Check if the server failed to provide a valid response
                if (!json.StartsWith("["))
                {
                    Configuration.ServerResponses.ServerResponse? serverResponse = JsonConvert.DeserializeObject<Configuration.ServerResponses.ServerResponse>(json);
                    if (serverResponse == null)
                    {
                        throw new System.Net.WebException("Could not deserialize server response");
                    }

                    if (serverResponse?.StatusCode != System.Net.HttpStatusCode.OK)
                    {
                        throw new System.Net.WebException("Could not retrieve configuration settings from the server. Response: " + serverResponse!.StatusCode.ToString());
                    }
                }

                obj = JsonConvert.DeserializeObject<T>(json)!;

                return true;
            }
            catch (Exception e)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(e.Message);
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError(e.StackTrace);
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogErrorToServerConsole(errorMessage);
            }

            obj = default(T)!;
            if (obj == null && !typeof(T).IsArray)
            {
                obj = (T)Activator.CreateInstance(typeof(T));
            }

            return false;
        }
    }
}
