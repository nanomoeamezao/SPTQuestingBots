using QuestingBots.Helpers;
using QuestingBots.Utils;
using System;
using System.Linq;
using UnityEngine;

namespace QuestingBots.Components
{
    public class QuestValidationComponent : MonoBehaviour
    {
        public QuestValidationComponent(IntPtr pointer) : base(pointer) { }

        private bool questsValidated;

        protected void Update()
        {
            if (questsValidated || !ManagedSingleton<ConfigUtil>.Instance.CurrentConfig.Questing.Enabled)
            {
                return;
            }

            questsValidated = true;
            var logger = ManagedSingleton<LoggingUtil>.Instance;
            try
            {
                string[] maps = ManagedSingleton<ConfigUtil>.Instance.GetQuestMapIds().ToArray();
                if (maps.Length == 0)
                {
                    logger.LogErrorToServerConsole($"Could not find quest files under {LoggingUtil.PluginDirectory}");
                    return;
                }

                bool allValidated = true;
                foreach (string map in maps)
                {
                    allValidated &= QuestHelpers.ValidateQuestFiles(map);
                }

                if (allValidated)
                {
                    logger.LogInfoToServerConsole($"Validated quest file structure for {maps.Length} maps");
                }
            }
            catch (Exception exception)
            {
                logger.LogErrorToServerConsole($"Could not validate quest files under {LoggingUtil.PluginDirectory}: {exception.Message}");
            }
        }
    }
}
