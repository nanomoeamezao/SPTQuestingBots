using SPTarkov.Server.Core.DI;

namespace QuestingBots.Routers.Internal;

internal static class RouteManager
{
    public static IEnumerable<RouteAction> GetRoutes(IEnumerable<IRouteInfo> routes) =>
        routes.Select(route => route.Action).OfType<RouteAction>();
}
