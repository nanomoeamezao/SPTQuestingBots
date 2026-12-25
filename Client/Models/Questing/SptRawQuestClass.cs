using EFT.Quests;

namespace QuestingBots.Models.Questing
{
    public sealed class SptRawQuestClass(QuestTemplate template, string sptQuestName)
    {
        public string Id => template.Id;
        public string Name => template.Name;
        public string SptQuestName { get; } = sptQuestName;
        public int Level => template.Level;
        public QuestTemplate.EQuestType QuestType => template.QuestType;
        public ConditionsDict Conditions => template.Conditions;
    }
}
