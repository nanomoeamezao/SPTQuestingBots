using Comfort.Common;
using EFT;
using QuestingBots.ExternalMods.Functions.Loot;
using QuestingBots.ExternalMods.Interop;
using QuestingBots.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace QuestingBots.ExternalMods.LoadedModInfo
{
    public class LootingBotsModInfo : AbstractExternalModInfo
    {
        public override string GUID { get; } = "me.skwizzy.lootingbots";

        public override bool CheckInteropAvailability()
        {
            if (LootingBotsInterop.Init())
            {
                CanUseInterop = true;
            }
            else
            {
                QuestingBots.Utils.ManagedSingleton<LoggingUtil>.Instance.LogWarning("Looting Bots API is incompatible. Using EFT looting. Install the matching Looting Bots 2.0.0 SPT 5 build to use Looting Bots integration.");
            }

            return CanUseInterop;
        }

        public override AbstractLootFunction CreateLootFunction(BotOwner _botOwner)
        {
            if (!CanUseInterop)
            {
                return base.CreateLootFunction(_botOwner);
            }

            return new LootingBotsLootFunction(_botOwner);
        }
    }
}
