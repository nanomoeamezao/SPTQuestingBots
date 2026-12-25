using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using EFT;

namespace QuestingBots.BotLogic.HiveMind
{
    public class BotHiveMindWantsToLootSensor : BotHiveMindAbstractSensor
    {
        private readonly Dictionary<BotOwner, DateTime> botLastLootingTime = new();

        public BotHiveMindWantsToLootSensor() : base(false)
        {

        }

        public override void RegisterBot(BotOwner bot)
        {
            base.RegisterBot(bot);

            if (!botLastLootingTime.ContainsKey(bot))
            {
                botLastLootingTime.Add(bot, DateTime.MinValue);
            }
        }

        internal override void UnregisterBot(BotOwner bot)
        {
            base.UnregisterBot(bot);
            botLastLootingTime.Remove(bot);
        }

        public override void UpdateForBot(BotOwner bot, bool wantsToLoot)
        {
            base.UpdateForBot(bot, wantsToLoot);

            if (wantsToLoot && (bot != null))
            {
                botLastLootingTime[bot] = DateTime.Now;
            }
        }

        public DateTime GetLastLootingTimeForBoss(BotOwner bot)
        {
            if ((bot == null) || !BotHiveMindMonitor.botGroupLeaders.ContainsKey(bot) || (BotHiveMindMonitor.botGroupLeaders[bot] == null))
            {
                return DateTime.MinValue;
            }

            return botLastLootingTime[bot];
        }
    }
}
