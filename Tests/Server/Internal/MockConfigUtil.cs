using QuestingBots.Utils;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Utils;

namespace QuestingBots.Server.Internal;

internal sealed class MockConfigUtil(string serverModDirectory, string configDirectory) : ConfigUtil(new ModHelper(new FileUtil(), DatabaseModificationTests.Json))
{
    protected override string ConfigFileDirectory => configDirectory;
    protected override string GetServerModDirectory() => serverModDirectory;
}
