using Comfort.Common;
using EFT;
using QuestingBots.Components.Spawning;
using QuestingBots.Utils;
using SPTushonka.Reflection.Patching;
using System.Reflection;

namespace QuestingBots.Patches.Spawning
{
    public class AddEnemyPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return typeof(PmcLostLeaderHostilityRule).GetMethod(nameof(PmcLostLeaderHostilityRule.EvaluateHostility), new[] { typeof(BotGroupInnerHostilityData), typeof(PlayerHostilityData) })!;
        }

        [PatchPostfix]
        protected static void PatchPostfix(ref BotHostilityStatus __result, BotGroupInnerHostilityData botGroupHostilityData, PlayerHostilityData playerHostilityData)
        {
            if (__result != BotHostilityStatus.Enemy || !playerHostilityData.Player.IsYourPlayer || !Singleton<GameWorld>.Instantiated)
            {
                return;
            }

            var manager = Singleton<GameWorld>.Instance.GetComponent<BotGenerationManager>();
            var owner = botGroupHostilityData.OwnedGroup.TryCast<BotsGroup>()?._initialBot;
            if (owner == null || manager == null || !manager.TryGetBotGroupFromAnyGenerator(owner, out _))
            {
                return;
            }

            __result = BotHostilityStatus.Undefined;
            if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.BotHostilityChanges))
            {
                ManagedSingleton<LoggingUtil>.Instance.LogWarning("Ignored the stock PMC lost-leader hostility rule for a generated squad");
            }
        }
    }
}
