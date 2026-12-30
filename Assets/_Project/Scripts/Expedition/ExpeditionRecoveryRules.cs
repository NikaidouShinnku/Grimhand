using Grimhand.Expedition.Model;

namespace Grimhand.Expedition
{
    /// <summary>战斗外续航：每场胜利小回复，击败章节 Boss 后全队回满并唤醒倒下的队员。</summary>
    public static class ExpeditionRecoveryRules
    {
        public const int VictoryHealPercent = 8;
        public const int DownedReviveHpPercent = 20;
        public const int BossVictoryHealPercent = 100;
        public const int CampfireHealPercent = 30;

        public static void ApplyVictoryRecovery(ExpeditionRunState run, bool isBoss)
        {
            if (run?.Party == null || run.IsTutorialRun)
                return;

            foreach (var member in run.Party)
            {
                if (member == null || member.MaxHp <= 0)
                    continue;

                if (member.Hp <= 0 && !isBoss)
                {
                    member.Hp = System.Math.Max(1, member.MaxHp * DownedReviveHpPercent / 100);
                    continue;
                }

                Heal(member, isBoss ? BossVictoryHealPercent : VictoryHealPercent);
            }
        }

        public static void Heal(PartyMemberSnapshot member, int percent)
        {
            if (member == null || member.MaxHp <= 0)
                return;

            var amount = System.Math.Max(1, member.MaxHp * percent / 100);
            member.Hp = System.Math.Min(member.MaxHp, System.Math.Max(0, member.Hp) + amount);
        }
    }
}
