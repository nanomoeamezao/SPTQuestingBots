using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using QuestingBots.Helpers;
using QuestingBots.Patches;
using QuestingBots.Server.Internal;
using QuestingBots.Services;
using QuestingBots.Services.Spawning;
using QuestingBots.Utils;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Quest;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using Quest = SPTarkov.Server.Core.Models.Eft.Common.Tables.Quest;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Json;

namespace QuestingBots.Server;

internal sealed class DatabaseModificationTests(string runtime, string scratch)
{
    internal static readonly JsonUtil Json = new([new SptJsonConverterRegistrator()]);

    public static async Task Main(string[] args)
    {
        string scratch = Path.Combine(AppContext.BaseDirectory, "test-fixtures", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        try
        {
            var tests = new DatabaseModificationTests(args.Single(), scratch);
            BuildPropertyTests.Verify();
            await tests.MissingOrMismatchedClientKeepsWaves();
            await tests.SpawnerOffKeepsObjectives();
            await tests.SpawnerOwnsOnlyEnabledPmcWaves();
            await tests.InvalidConfigKeepsWaves();
            await tests.PlayerScavConversionHasWorkingPatch();
            await tests.EnsureBrainsCanBeBlacklisted();
            await tests.VerifyRouteDependencyInjection();
            await tests.VerifyRoutePayloads();
            Console.WriteLine("PASS server metadata, wave ownership, fail-open stock populations, route payloads and brain blacklists");
        }
        finally
        {
            Directory.Delete(scratch, true);
        }
    }

    private async Task MissingOrMismatchedClientKeepsWaves()
    {
        foreach (string? fixtureName in new string?[] { null, "legacy" })
        {
            var (config, logger) = CreateFixture(fixtureName, fixtureName ?? "missing");
            var (bots, locations, table) = LoadWaves();
            string before = Snapshot(bots, locations, table);
            await LoadMod(config, logger, bots, locations, table);
            Check(!config.CurrentConfig.Enabled, "Missing or incompatible client left Questing Bots enabled");
            Check(Snapshot(bots, locations, table) == before, "Missing or incompatible client changed stock populations");
        }
    }

    private async Task SpawnerOffKeepsObjectives()
    {
        var (config, logger) = CreateFixture("matching", "off");
        config.CurrentConfig.BotSpawns.Enabled = false;
        config.CurrentConfig.AdjustPScavChance.Enabled = false;
        var (bots, locations, table) = LoadWaves();
        string before = Snapshot(bots, locations, table);
        await LoadMod(config, logger, bots, locations, table);
        Check(Snapshot(bots, locations, table) == before, "Turning the spawner off changed stock populations");
        Check(config.CurrentConfig.Enabled && config.CurrentConfig.Questing.Enabled, "Turning the spawner off also disabled objectives");

    }

    private async Task VerifyRoutePayloads()
    {
        var (config, logger) = CreateFixture("matching", "routes");
        var inRaid = ReadConfig<InRaidConfig>("inraid");
        var pmc = ReadConfig<PmcConfig>("pmc");
        string database = Path.Combine(runtime, "SPT_Data", "database");
        var globals = Json.DeserializeFromFile<GlobalTable>(Path.Combine(database, "globals.json"))!;
        var quests = Json.DeserializeFromFile<Dictionary<MongoId, Quest>>(Path.Combine(database, "templates", "quests.json"))!;
        var templates = Activator.CreateInstance<TemplateTable>();
        typeof(TemplateTable).GetProperty(nameof(TemplateTable.Quests))!.SetValue(templates, quests);
        var helper = new QuestHelper(null!, templates, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, null!, null!, null!);

        async Task<JsonDocument> ReadRoute(string type, string route, params object[] dependencies)
        {
            var routerType = typeof(QuestingBots_Server).Assembly.GetType("QuestingBots.Routers." + type)!;
            var router = (StaticRouter)Activator.CreateInstance(routerType, [logger, config, Json, .. dependencies])!;
            string path = SharedRouterHelpers.GetRoutePath(route);
            object payload = await router.HandleStaticAsync(path, "{}", new MongoId("000000000000000000000001"), "", default);
            return JsonDocument.Parse((string)payload);
        }

        using var configPayload = await ReadRoute("ConfigRouter", "GetConfig");
        Check(configPayload.RootElement.GetProperty("questing").GetProperty("enabled").GetBoolean(), "Objectives missing from config route");
        using var questPayload = await ReadRoute("EFTQuestSettingsRouter", "GetEFTQuestSettings");
        Check(questPayload.RootElement.EnumerateObject().Any(), "Quest settings route returned no settings");
        using var positionsPayload = await ReadRoute("ZoneAndItemPositionsRouter", "GetZoneAndItemQuestPositions");
        Check(positionsPayload.RootElement.EnumerateObject().Any(), "Quest positions route returned no positions");
        using var scavPayload = await ReadRoute("ScavRaidSettingsRouter", "GetScavRaidSettings");
        Check(scavPayload.RootElement.GetProperty("default").GetProperty("reductionPercentWeights").GetProperty("30").GetInt32() > 0,
            "The player Scav settings route returned no default weights");
        using var extracts = await ReadRoute("CarExtractNamesRouter", "GetCarExtractNames", inRaid);
        Check(extracts.RootElement.GetArrayLength() > 0, "Extract route returned no car extracts");
        using var faction = await ReadRoute("USECChanceRouter", "GetUSECChance", pmc);
        Check(faction.RootElement.GetProperty("data").GetDouble() == pmc.IsUsec, "USEC route disagreed with the stock server configuration");
        using var timing = await ReadRoute("RaidTimingRouter", "GetRaidTiming", globals);
        Check(timing.RootElement.GetProperty("data").GetDouble() == globals.Configuration.Exp.MatchEnd.SurvivedSecondsRequirement,
            "Raid timing route disagreed with the stock server configuration");
        using var questTemplates = await ReadRoute("QuestTemplatesRouter", "GetAllQuestTemplates", helper);
        Check(questTemplates.RootElement.GetArrayLength() == quests.Count && quests.Count > 0,
            "Quest templates route did not return all the loaded templates");
    }

    private async Task VerifyRouteDependencyInjection()
    {
        var (config, logger) = CreateFixture("matching", "route-di");
        var routerType = typeof(QuestingBots_Server).Assembly.GetType("QuestingBots.Routers.CarExtractNamesRouter")!;
        var services = new ServiceCollection()
            .AddSingleton<ConfigUtil>(config)
            .AddSingleton(logger)
            .AddSingleton(Json)
            .AddSingleton(ReadConfig<InRaidConfig>("inraid"))
            .AddTransient(routerType);
        using var provider = services.BuildServiceProvider();
        using var startupScope = provider.CreateScope();
        using var hostingScope = provider.CreateScope();

        string path = SharedRouterHelpers.GetRoutePath("GetCarExtractNames");
        foreach (var scope in new[] { startupScope, hostingScope })
        {
            var router = (StaticRouter)scope.ServiceProvider.GetRequiredService(routerType);
            object payload = await router.HandleStaticAsync(path, "{}", new MongoId("000000000000000000000001"), "", default);
            using var extracts = JsonDocument.Parse((string)payload);
            Check(extracts.RootElement.GetArrayLength() > 0, "A new router lifetime did not serve configured extracts");
        }
    }

    private async Task SpawnerOwnsOnlyEnabledPmcWaves()
    {
        var (config, logger) = CreateFixture("matching", "owned");
        config.CurrentConfig.BotSpawns.PMCs.DisabledMaps = ["factory4_night"];
        config.CurrentConfig.BotSpawns.PScavs.Enabled = false;
        config.CurrentConfig.AdjustPScavChance.Enabled = false;
        var (bots, locations, table) = LoadWaves();
        var day = table.Factory4Day.Base;
        var night = table.Factory4Night.Base;
        int nightWaves = night.BossLocationSpawn.Count;
        var stockBossWaves = day.BossLocationSpawn.Where(wave => !DatabaseHelpers.PMCRoleNames.Contains(wave.BossName)).ToArray();
        var customPmc = day.BossLocationSpawn.First(wave => DatabaseHelpers.PMCRoleNames.Contains(wave.BossName));
        locations.CustomWaves!.Boss["factory4_day"] = [customPmc, .. stockBossWaves];
        int normalWaves = day.Waves.Count;
        Check(day.BossLocationSpawn.Count > stockBossWaves.Length, "The fixture has no stock PMC waves");

        var service = await LoadMod(config, logger, bots, locations, table);
        Check(config.CurrentConfig.Enabled && config.CurrentConfig.BotSpawns.Enabled, "The matching client could not enable spawning");
        Check(day.BossLocationSpawn.SequenceEqual(stockBossWaves), "PMC ownership removed unrelated stock boss waves or left stock PMCs");
        Check(locations.CustomWaves!.Boss["factory4_day"].SequenceEqual(stockBossWaves), "PMC ownership removed unrelated custom boss waves");
        Check(day.Waves.Count == normalWaves, "PMC ownership changed stock Scav waves");
        Check(night.BossLocationSpawn.Count == nightWaves, "The spawner changed PMC waves on an excluded map");

        string once = Snapshot(bots, locations, table);
        await service.OnLoadAsync(default);
        Check(Snapshot(bots, locations, table) == once, "Re-entering the load callback applied spawn changes twice");
    }

    private async Task InvalidConfigKeepsWaves()
    {
        string original = Path.Combine(AppContext.BaseDirectory, "Config");
        string invalid = Path.Combine(scratch, "invalid-config");
        Directory.CreateDirectory(invalid);
        foreach (string path in Directory.EnumerateFiles(original))
        {
            File.Copy(path, Path.Combine(invalid, Path.GetFileName(path)));
        }

        string pathToConfig = Path.Combine(invalid, "config.json");
        const string invalidJson = "{ invalid config";
        File.WriteAllText(pathToConfig, invalidJson);
        var (config, logger) = CreateFixture("matching", "invalid", invalid);
        var (bots, locations, table) = LoadWaves();
        string before = Snapshot(bots, locations, table);
        await LoadMod(config, logger, bots, locations, table);
        Check(!config.CurrentConfig.Enabled && Snapshot(bots, locations, table) == before, "Invalid config changed stock populations");
        Check(File.ReadAllText(pathToConfig) == invalidJson, "Invalid config was rewritten");

        (config, logger) = CreateFixture("matching", "invalid-cap-data");
        config.CurrentConfig.BotSpawns.BotCapAdjustments.MapSpecificAdjustments = null!;
        (bots, locations, table) = LoadWaves();
        before = Snapshot(bots, locations, table);
        await LoadMod(config, logger, bots, locations, table);
        Check(!config.CurrentConfig.Enabled && Snapshot(bots, locations, table) == before,
            "An invalid cap override allowed partial population changes");
    }

    private async Task PlayerScavConversionHasWorkingPatch()
    {
        var (config, logger) = CreateFixture("matching", "scav-patch");
        var (bots, locations, table) = LoadWaves();
        Check(bots.ChanceAssaultScavHasPlayerScavName > 0, "The fixture has no stock player Scav conversion");
        var patch = new GenerateBotWavePatch(logger, null!, null!);
        await new QuestingBots_Server(logger, config, new ModIntegrityTestingUtil(logger)).OnLoadAsync(default);
        await new InitSpawningSystemService(logger, config, bots, locations, table, [patch]).OnLoadAsync(default);
        Check(patch.IsActive && bots.ChanceAssaultScavHasPlayerScavName == 0,
            "The player Scav conversion patch did not activate before disabling stock conversion");
    }

    private async Task EnsureBrainsCanBeBlacklisted()
    {
        var (config, logger) = CreateFixture("matching", "blacklist");
        var pmc = ReadConfig<PmcConfig>("pmc");
        var bots = ReadConfig<BotConfig>("bot");
        var pmcBrains = pmc.PmcType.Values.SelectMany(maps => maps.Values).First();
        var scavBrains = bots.PlayerScavBrainType.Values.First();
        var blacklisted = config.CurrentConfig.BotSpawns.BlacklistedPMCBotBrains.First();
        pmcBrains[blacklisted] = 100;
        scavBrains[blacklisted] = 100;
        var service = new UpdatePMCAndPScavBrainTypesService(logger, config, pmc, bots);
        await service.OnLoadAsync(default);
        Check(!pmc.PmcType.Values.SelectMany(maps => maps.Values).Any(brains => brains.ContainsKey(blacklisted)),
            "A blacklisted PMC brain remained available");
        Check(!bots.PlayerScavBrainType.Values.Any(brains => brains.ContainsKey(blacklisted)),
            "A blacklisted player Scav brain remained available");
    }

    private (MockConfigUtil, LoggingUtil) CreateFixture(string? clientFixture, string testName, string? configDirectory = null)
    {
        string root = Path.Combine(scratch, testName);
        if (clientFixture != null)
        {
            string plugin = Path.Combine(root, "BepInEx", "plugins", "QuestingBots");
            Directory.CreateDirectory(plugin);
            File.Copy(Path.Combine(AppContext.BaseDirectory, clientFixture, "QuestingBots-Client.dll"),
                Path.Combine(plugin, "QuestingBots-Client.dll"));
        }

        var config = new MockConfigUtil(Path.Combine(root, "SPT_Runtime", "user", "mods", "QuestingBots"),
            configDirectory ?? Path.Combine(AppContext.BaseDirectory, "Config"));
        return (config, new LoggingUtil(new MockLogger<QuestingBots_Server>(), config));
    }

    private (BotConfig, LocationConfig, LocationTable) LoadWaves() => (
        ReadConfig<BotConfig>("bot"),
        ReadConfig<LocationConfig>("location"),
        new LocationTable
        {
            Factory4Day = ReadMap("factory4_day"),
            Factory4Night = ReadMap("factory4_night"),
            Bigmap = null!, Interchange = null!, Laboratory = null!, Lighthouse = null!, Lighthouse2 = null!,
            RezervBase = null!, Shoreline = null!, TarkovStreets = null!, Labyrinth = null!, Woods = null!,
            Sandbox = null!, SandboxStart = null!, SandboxHigh = null!, Icebreaker = null!, Base = null!
        });

    private T ReadConfig<T>(string name) => Json.DeserializeFromFile<T>(Path.Combine(runtime, "SPT_Data", "configs", $"{name}.json"))!;
    private Location ReadMap(string map) => new()
    {
        Base = Json.DeserializeFromFile<LocationBase>(Path.Combine(runtime, "SPT_Data", "database", "locations", map, "base.json"))!
    };

    private static string Snapshot(BotConfig bots, LocationConfig locations, LocationTable table) =>
        Json.Serialize(new
        {
            bots.ChanceAssaultScavHasPlayerScavName, bots.MaxBotCap, locations.CustomWaves, locations.RolledBossWaves,
            locations.RogueLighthouseSpawnTimeSettings,
            Maps = table.GetDictionary().Values.Where(map => map?.Base != null).Select(map => new
            {
                map.Base.Id, map.Base.Waves, map.Base.BossLocationSpawn
            })
        })!;

    private static async Task<InitSpawningSystemService> LoadMod(ConfigUtil config, LoggingUtil logger,
        BotConfig bots, LocationConfig locations, LocationTable table)
    {
        await new QuestingBots_Server(logger, config, new ModIntegrityTestingUtil(logger)).OnLoadAsync(default);
        var service = new InitSpawningSystemService(logger, config, bots, locations, table, []);
        await service.OnLoadAsync(default);
        return service;
    }

    internal static void Check(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
