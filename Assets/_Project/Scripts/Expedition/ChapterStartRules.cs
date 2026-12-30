using Grimhand.Expedition.Model;

namespace Grimhand.Expedition
{
    /// <summary>章节解锁与直接从后续章节出发时的补给。</summary>
    public static class ChapterStartRules
    {
        public const int SupplyXpPerSkippedChapter = 220;
        public const int SupplyGoldPerSkippedChapter = 200;
        public const int SupplyRelicsPerSkippedChapter = 4;
        public const int SupplyPacksPerSkippedChapter = 4;

        public static int HighestUnlockedChapter(CampMetaState meta) =>
            meta == null ? 1 : System.Math.Max(1, System.Math.Min(ExpeditionRegionRules.ChapterCount, meta.HighestChapterUnlocked));

        public static bool IsUnlocked(CampMetaState meta, int chapter) => chapter <= HighestUnlockedChapter(meta);

        /// <summary>击败某章 Boss 后解锁下一章的直接出发。</summary>
        public static bool RecordBossVictory(CampMetaState meta, int floor)
        {
            if (meta == null || !ExpeditionRegionRules.IsMandatoryBossLayer(floor))
                return false;

            var next = System.Math.Min(ExpeditionRegionRules.ChapterCount, ExpeditionRegionRules.ChapterOf(floor) + 1);
            if (next <= meta.HighestChapterUnlocked)
                return false;

            meta.HighestChapterUnlocked = next;
            return true;
        }

        public static int SkippedChapters(int mapStartLayer) =>
            ExpeditionRegionRules.IsBossTestStartLayer(mapStartLayer)
                ? 0
                : ExpeditionRegionRules.ChapterOf(mapStartLayer) - 1;

        /// <summary>直接从后续章节出发时的开局卡包，按跳过章节的平均收益补发。</summary>
        public static ExpeditionRewardPickup BuildSupplyPickup(int skippedChapters)
        {
            var pickup = new ExpeditionRewardPickup
            {
                Kind = RewardPickupKind.EventOrShrine,
                HeaderText = "先遣队补给"
            };
            for (var i = 0; i < SupplyPacksPerSkippedChapter * skippedChapters; i++)
                pickup.CardPacks.Add(new CardPackRewardEntry { PackId = CardPackIds.Advanced });

            return pickup;
        }
    }
}
