using Grimhand.Battle.Model;
using Grimhand.Core;

namespace Grimhand.Expedition
{
    /// <summary>
    /// 敌人强度 = 按强度刻度的线性成长 × 章节系数。
    /// 线性成长：每格 HP +1.5，每 5 格伤害 / 护甲 +1；章节系数单独调节普通怪与 Boss。
    /// </summary>
    public static class EnemyFloorScaling
    {
        public const float HpBonusPerFloor = 1.5f;
        public const int DamageBonusEveryFloors = 5;
        public const int BlockBonusEveryFloors = 5;

        /// <summary>各章普通 / 精英怪的生命、伤害系数（%）。</summary>
        public static readonly int[] ChapterHpPercent = { 75, 102, 142 };
        public static readonly int[] ChapterDamagePercent = { 76, 94, 118 };

        /// <summary>各章 Boss 的生命、伤害系数（%）。</summary>
        public static readonly int[] BossHpPercent = { 62, 120, 350 };
        public static readonly int[] BossDamagePercent = { 66, 98, 155 };

        public const int GhostQueenPercent = 82;

        /// <summary>深渊契约「宿敌」：在海渊半路再次出现的旧首领。</summary>
        public const int ReturningBossHpPercent = 190;
        public const int ReturningBossDamagePercent = 128;

        public static void Apply(CombatantConfig combatant, int floor, BattleRng rng, bool isBossBattle = false,
            bool linearGrowth = true)
        {
            if (combatant == null || combatant.Team != TeamSide.Enemy)
                return;

            var chapter = ExpeditionRegionRules.ChapterOf(floor) - 1;
            var hpPercent = (isBossBattle ? BossHpPercent : ChapterHpPercent)[chapter];
            var damagePercent = (isBossBattle ? BossDamagePercent : ChapterDamagePercent)[chapter];

            if (isBossBattle && ExpeditionRegionRules.IsAbyssLayer(floor) && floor < ExpeditionRegionRules.AbyssBossLayer)
            {
                hpPercent = ReturningBossHpPercent;
                damagePercent = ReturningBossDamagePercent;
            }

            // 幽灵女王自带召唤与激怒，同样系数下明显强于骷髅王，单独压低。
            if (isBossBattle && combatant.CharacterDefinitionId == GhostQueenBossEncounterBuilder.CharacterId)
            {
                hpPercent = hpPercent * GhostQueenPercent / 100;
                damagePercent = damagePercent * GhostQueenPercent / 100;
            }

            // Boss 模板自带该层数值，只套章节系数，不叠线性成长。
            var threat = linearGrowth ? ExpeditionRegionRules.ToThreatFloor(floor) : 1;
            var damageBonus = threat / DamageBonusEveryFloors;
            var blockBonus = threat / BlockBonusEveryFloors;
            var hpBonus = HpBonusPerFloor * (threat - 1);

            combatant.MaxHp = System.Math.Max(
                1, (int)System.Math.Round((combatant.MaxHp + hpBonus) * hpPercent / 100f));
            combatant.BaseAttack = 0;
            combatant.BaseDefense = 0;

            ScaleTemplates(combatant.DeckTemplates, damageBonus, blockBonus, damagePercent);
            ScaleTemplates(combatant.SkillPoolCandidates, damageBonus, blockBonus, damagePercent);
        }

        static void ScaleTemplates(
            System.Collections.Generic.List<CardTemplate> templates,
            int damageBonus,
            int blockBonus,
            int damagePercent)
        {
            if (templates == null)
                return;

            foreach (var template in templates)
                ScaleTemplate(template, damageBonus, blockBonus, damagePercent);
        }

        static void ScaleTemplate(CardTemplate template, int damageBonus, int blockBonus, int damagePercent)
        {
            if (template?.Actions == null)
                return;

            foreach (var action in template.Actions)
            {
                action.ScaleWithAttack = false;
                action.ScaleWithDefense = false;

                if (action.Type == EffectActionType.DealDamage && action.Value > 0)
                    action.Value = System.Math.Max(
                        1, (int)System.Math.Round((action.Value + damageBonus) * damagePercent / 100f));

                if (action.Type == EffectActionType.GainBlock && action.Value > 0)
                    action.Value += blockBonus;
            }
        }
    }
}
