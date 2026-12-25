using System.Runtime.Serialization;
using System.Text.Json;
using QuestingBots.Helpers;
using QuestingBots.Utils;
using QuestingBots.Utils.ModIntegrityTests;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;

namespace QuestingBots;

[Injectable(TypePriority = OnLoadOrder.Preload)]
public class QuestingBots_Server : IOnLoad
{
    public const int LOAD_ORDER_OFFSET = 1;

    private LoggingUtil _loggingUtil;
    private ConfigUtil _configUtil;
    private ModIntegrityTestingUtil _modIntegrityTestingUtil;

    public QuestingBots_Server(LoggingUtil loggingUtil, ConfigUtil configUtil, ModIntegrityTestingUtil modIntegrityTestingUtil)
    {
        _loggingUtil = loggingUtil;
        _configUtil = configUtil;
        _modIntegrityTestingUtil = modIntegrityTestingUtil;
    }

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (_configUtil.CurrentConfig.IsModEnabled())
            {
                RunModIntegrityCheck();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SerializationException or
            JsonException or InvalidOperationException or ArgumentException or NullReferenceException)
        {
            _configUtil.DisableMod();
            _loggingUtil.Error($"Invalid or unavailable Questing Bots configuration. Disabling mod. {ex.Message}");
        }

        return Task.CompletedTask;
    }

    private void RunModIntegrityCheck()
    {
        var spawning = _configUtil.CurrentConfig.BotSpawns;
        if (spawning.Enabled)
        {
            ArgumentNullException.ThrowIfNull(spawning.PMCs.DisabledMaps);
            ArgumentNullException.ThrowIfNull(spawning.PScavs.DisabledMaps);
            ArgumentNullException.ThrowIfNull(spawning.BotCapAdjustments.MapSpecificAdjustments);
        }

        _modIntegrityTestingUtil.AddTest(new ClientLibraryExistsTest(_configUtil));
        _modIntegrityTestingUtil.AddTest<ArrayIsValidTest>(_configUtil.CurrentConfig.Questing.BotQuests.EFTQuests.LevelRange, true);
        _modIntegrityTestingUtil.AddTest<ArrayIsValidTest>(_configUtil.CurrentConfig.BotSpawns.PMCs.FractionOfMaxPlayersVsRaidET, false);
        _modIntegrityTestingUtil.AddTest<ArrayIsValidTest>(_configUtil.CurrentConfig.BotSpawns.PMCs.BotsPerGroupDistribution, true);
        _modIntegrityTestingUtil.AddTest<ArrayIsValidTest>(_configUtil.CurrentConfig.BotSpawns.PMCs.BotDifficultyAsOnline, true);
        _modIntegrityTestingUtil.AddTest<ArrayIsValidTest>(_configUtil.CurrentConfig.BotSpawns.PScavs.BotsPerGroupDistribution, true);
        _modIntegrityTestingUtil.AddTest<ArrayIsValidTest>(_configUtil.CurrentConfig.BotSpawns.PScavs.BotDifficultyAsOnline, true);
        _modIntegrityTestingUtil.AddTest<ArrayIsValidTest>(_configUtil.CurrentConfig.AdjustPScavChance.ChanceVsTimeRemainingFraction, false);

        if (_configUtil.CurrentConfig.Questing.Enabled)
        {
            _ = _configUtil.EFTQuestSettings;
            _ = _configUtil.ZoneAndItemQuestPositions;
        }

        if (_configUtil.CurrentConfig.BotSpawns is { Enabled: true, PScavs.Enabled: true })
        {
            ValidateScavRaidSettings();
        }

        if (_modIntegrityTestingUtil.RunAllTestsAndVerifyAllPassed())
        {
            return;
        }

        _modIntegrityTestingUtil.LogAllFailureMessages();
        _loggingUtil.Error("Mod integrity check failed. Disabling mod.");

        _configUtil.DisableMod();
    }

    private void ValidateScavRaidSettings()
    {
        if (!_configUtil.ScavRaidSettings.ContainsKey("default") ||
            _configUtil.ScavRaidSettings.Values.Any(settings => settings?.ReductionPercentWeights == null ||
                !settings.ReductionPercentWeights.Values.Any(weight => weight > 0) ||
                settings.ReductionPercentWeights.Any(pair => pair.Value < 0 ||
                    !double.TryParse(pair.Key, System.Globalization.CultureInfo.InvariantCulture, out double percent) ||
                    !double.IsFinite(percent) || percent < 0 || percent > 100)))
        {
            throw new InvalidOperationException("scavRaidSettings.json needs valid nonempty spawn weights and a default map entry.");
        }
    }
}
