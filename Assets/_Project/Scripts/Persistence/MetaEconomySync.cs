using Grimhand.Expedition;

namespace Grimhand.Persistence
{
    public static class MetaEconomySync
    {
        /// <summary>远征内累计获得多少金币，就同步多少局外黄金；局内花钱不影响入账；深渊契约按等级加成。</summary>
        public static void SyncMetaGoldFromRun(PlayerProfileState profile, ExpeditionRunState run)
        {
            if (profile?.ActiveRun == null || run == null)
                return;

            var carried = DifficultyRules.ScaleCarriedGold(run.TotalGoldGained, run.Difficulty);
            var delta = carried - profile.ActiveRun.MetaGoldSyncedRunGold;
            if (delta <= 0)
                return;

            profile.AccountGold += delta;
            profile.ActiveRun.MetaGoldSyncedRunGold = carried;
        }
    }
}
