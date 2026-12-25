using Comfort.Common;
using Diz.LanguageExtensions;
using EFT;
using EFT.InventoryLogic;
using QuestingBots.ExternalMods.Functions;
using QuestingBots.Helpers;
using QuestingBots.Utils;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace QuestingBots.ExternalMods.Functions.NetworkTransactions
{
    public abstract class AbstractRunNetworkTransactionFunctions : AbstractBaseExternalFunctionForBot
    {
        public AbstractRunNetworkTransactionFunctions(BotOwner botOwner) : base (botOwner)
        {

        }

        public virtual bool TryMoveItem(OperationResult<MoveResult> moveResult)
        {
            if (moveResult.Failed)
            {
                return false;
            }

            if (moveResult.Value.Item.Parent?.Equals(moveResult.Value.To) == true)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Item " + moveResult.Value.Item.LocalizedName() + " is already in the inventory of " + BotOwner.GetText());
                return true;
            }

            InventoryController inventoryController = BotOwner.GetInventoryController();
            Callback callback = (Action<IResult>)MoveItemCallback;

            if (QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestingActions))
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Moving item " + moveResult.Value.Item.LocalizedName() + " to inventory of " + BotOwner.GetText() + "...");
            }

            // Execute the transation to transfer the key to the bot
            var networkTask = inventoryController.TryRunNetworkTransaction(moveResult, callback);

            return !networkTask.IsFaulted;
        }

        protected void MoveItemCallback(IResult result)
        {
            if (result.Succeed && QuestingBotsPluginConfig.VerboseLogging.Value.HasFlag(VerboseLoggingType.QuestingActions))
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogInfo("Moved item to inventory of " + BotOwner.GetText());
            }

            if (result.Failed)
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogError("Could not move item to inventory of " + BotOwner.GetText() + " - Error " + result.ErrorCode + ": " + result.Error);
            }
        }
    }
}
