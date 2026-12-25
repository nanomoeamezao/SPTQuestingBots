using QuestingBots.Configuration.ServerResponses;
using QuestingBots.Helpers;
using QuestingBots.Routers.Internal;
using QuestingBots.Utils;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;

namespace QuestingBots.Routers;

[Injectable]
internal class RaidTimingRouter(LoggingUtil logger, ConfigUtil config, JsonUtil jsonUtil, GlobalTable globals)
    : AbstractStaticRouter(["GetRaidTiming"], logger, config, jsonUtil)
{
    public override ValueTask<string?> HandleRoute(string routeName, RequestData routerData) =>
        new(ConfigHelpers.Serialize(new ServerResponse(globals.Configuration.Exp.MatchEnd.SurvivedSecondsRequirement)));
}
