using QuestingBots.Helpers;
using QuestingBots.Utils;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Utils;

namespace QuestingBots.Routers.Internal;

internal abstract class AbstractTypedDynamicRouter<T> : DynamicRouter, IRouteHandler where T : class, IRequestData
{
    protected ConfigUtil Config { get; private set; } = null!;

    protected LoggingUtil Logger { get; private set; } = null!;
    protected JsonUtil JsonUtil { get; private set; } = null!;

    protected AbstractTypedDynamicRouter(IEnumerable<string> routeNames, LoggingUtil logger, ConfigUtil config, JsonUtil jsonUtil)
        : this(routeNames, logger, config, jsonUtil, [])
    {
    }

    private AbstractTypedDynamicRouter(IEnumerable<string> routeNames, LoggingUtil logger, ConfigUtil config, JsonUtil jsonUtil,
        List<IRouteInfo> routes) : base(jsonUtil, RouteManager.GetRoutes(routes))
    {
        Config = config;
        Logger = logger;
        JsonUtil = jsonUtil;
        routes.AddRange(routeNames.Select(name => new TypedRouteInfo<T>(name, this)));
    }


    public virtual bool ShouldCreateRoutes() => Config.CurrentConfig.IsModEnabled();
    public virtual bool ShouldHandleRoutes() => true;

    public abstract ValueTask<string?> HandleRoute(string routeName, RequestData routerData);
}
