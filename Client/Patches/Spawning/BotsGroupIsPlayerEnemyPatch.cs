using Comfort.Common;
using EFT;
using QuestingBots.Components.Spawning;
using QuestingBots.Helpers;
using QuestingBots.Utils;
using SPTushonka.Reflection.Patching;
using System.Reflection;

namespace QuestingBots.Patches.Spawning
{
    public class BotsGroupIsPlayerEnemyPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(BotHostilityService).GetMethod(nameof(BotHostilityService.EvaluateHostility), new[] { typeof(BotGroupInnerHostilityData), typeof(BotHostilityData) })!;
        }

        [PatchPostfix]
        protected static void PatchPostfix(ref HostilityEvaluationResult __result, BotGroupInnerHostilityData botGroupInnerHostilityData, BotHostilityData botHostilityData)
        {
            if (!Singleton<GameWorld>.Instantiated || __result.Hostility == BotHostilityStatus.DeadTarget)
            {
                return;
            }

            var manager = Singleton<GameWorld>.Instance.GetComponent<BotGenerationManager>();
            var owner = botGroupInnerHostilityData.OwnedGroup.TryCast<BotsGroup>()?._initialBot;
            var target = botHostilityData.Player;
            if (owner == null || manager == null || target == null || !target.IsAI)
            {
                return;
            }

            if (manager.TryGetBotGroupFromAnyGenerator(owner, out var group) && group.ContainsProfile(target.Profile))
            {
                __result = new HostilityEvaluationResult(BotHostilityStatus.Ally, "Questing Bots generated squad");
            }
            else if (owner.WillBeAPMC() && target.Profile.WillBeAPMC())
            {
                __result = new HostilityEvaluationResult(BotHostilityStatus.Enemy, "Questing Bots PMC hostility");
            }

            if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.BotHostilityChanges))
            {
                ManagedSingleton<LoggingUtil>.Instance.LogInfo($"Group containing {owner.GetText()} evaluates {target.GetText()} as {__result.Hostility}");
            }
        }
    }
}
