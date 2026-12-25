using Comfort.Common;
using Newtonsoft.Json;
using QuestingBots.Helpers;
using System;
using System.IO;
using SPTushonka.Common.Http;

namespace QuestingBots.Utils
{
    internal class LoggingUtil
    {
        internal static string PluginDirectory => Path.Combine(BepInEx.Paths.PluginPath, ModInfo.MODNAME);

        private BepInEx.Logging.ManualLogSource _logger;

        private string _loggingPath = null!;
        public string LoggingPath
        {
            get
            {
                if (_loggingPath == null)
                {
                    _loggingPath = GetLoggingPath();
                }

                return _loggingPath;
            }
        }

        private string GetLoggingPath()
        {
            string path = Path.Combine(PluginDirectory, "log") + Path.DirectorySeparatorChar;
            LogInfo("Logging path: " + path);

            return path;
        }

        public LoggingUtil(BepInEx.Logging.ManualLogSource logger)
        {
            _logger = logger;
        }

        public void LogDebug(string message)
        {
            if (!QuestingBots.Utils.ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.IsDebugEnabled())
            {
                return;
            }

            _logger.LogDebug(message);
        }

        public void LogInfo(string message)
        {
            _logger.LogInfo(message);
        }

        public void LogWarning(string message)
        {
            _logger.LogWarning(message);
        }

        public void LogError(string message)
        {
            _logger.LogError(message);
        }

        public void LogDebugToServerConsole(string message)
        {
            LogDebug(message);
            ServerLog.Log(ModInfo.MODNAME, message, ServerLog.Debug);
        }

        public void LogInfoToServerConsole(string message)
        {
            LogInfo(message);
            ServerLog.Log(ModInfo.MODNAME, message, ServerLog.Information);
        }

        public void LogWarningToServerConsole(string message)
        {
            LogWarning(message);
            ServerLog.Log(ModInfo.MODNAME, message, ServerLog.Warning);
        }

        public void LogErrorToServerConsole(string message)
        {
            LogError(message);
            ServerLog.Log(ModInfo.MODNAME, message, ServerLog.Error);
        }

        public void CreateLogFile(string logName, string filename, string content)
        {
            try
            {
                if (!Directory.Exists(QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LoggingPath))
                {
                    Directory.CreateDirectory(QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LoggingPath);
                }

                File.WriteAllText(filename, content);

                LogDebug("Writing " + logName + " log file...done.");
            }
            catch (Exception e)
            {
                e.Data.Add("Filename", filename);
                LogError("Writing " + logName + " log file...failed!");
                LogError(e.ToString());
            }
        }

        public void AppendQuestLocationToCurrentLogFile(string filename, Models.Questing.StoredQuestLocation location)
        {
            try
            {
                string content = JsonConvert.SerializeObject(location, Formatting.Indented);

                if (!Directory.Exists(QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LoggingPath))
                {
                    Directory.CreateDirectory(QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LoggingPath);
                }

                if (File.Exists(filename))
                {
                    content = ",\n" + content;
                }

                File.AppendAllText(filename, content);

                LogInfo("Appended custom quest location: " + location.Name + " at " + location.Position.ToString());
            }
            catch (Exception e)
            {
                e.Data.Add("Filename", filename);
                e.Data.Add("LocationName", location.Name);
                LogError("Could not create custom quest location for " + location.Name);
                LogError(e.ToString());
            }
        }
    }
}