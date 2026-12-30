using System.Collections.Generic;
using Grimhand.Battle.Effects;
using Grimhand.Battle.Events;
using Grimhand.Battle.Model;
using Grimhand.Battle.Status;
using Grimhand.Core;

namespace Grimhand.Battle.Rules
{
    public enum MonsterVariant
    {
        None,
        Flame,
        Frost,
        Venom,
        Gold,
        Stone,
        Shadow
    }

    /// <summary>怪物变种：同一种颜色在任何怪物身上都代表同一种打法。</summary>
    public static class MonsterVariantCatalog
    {
        public const string Flame = "variant_flame";
        public const string Frost = "variant_frost";
        public const string Venom = "variant_venom";
        public const string Gold = "variant_gold";
        public const string Stone = "variant_stone";
        public const string Shadow = "variant_shadow";

        public const int FlameBurnStacks = 1;
        public const int FrostSlowStacks = 2;
        public const int DebuffTurns = 2;
        public const int VenomPoisonStacks = 3;
        public const int GoldTurnLimit = 3;
        public const int GoldReward = 20;
        public const int StoneReductionPercent = 50;
        public const int ShadowAttackPercent = 40;
        public const int ShadowSpeed = 3;

        static readonly (MonsterVariant Kind, string TraitId, string Prefix, int HpPercent)[] All =
        {
            (MonsterVariant.Flame, Flame, "赤焰", 90),
            (MonsterVariant.Frost, Frost, "寒霜", 92),
            (MonsterVariant.Venom, Venom, "剧毒", 90),
            (MonsterVariant.Gold, Gold, "黄金", 115),
            (MonsterVariant.Stone, Stone, "磐石", 86),
            (MonsterVariant.Shadow, Shadow, "暗影", 90)
        };

        public static MonsterVariant Of(CombatantState combatant) => Of(combatant?.Traits);

        public static MonsterVariant Of(IReadOnlyList<string> traits)
        {
            if (traits == null)
                return MonsterVariant.None;

            foreach (var trait in traits)
            {
                foreach (var entry in All)
                {
                    if (entry.TraitId == trait)
                        return entry.Kind;
                }
            }

            return MonsterVariant.None;
        }

        public static string TraitIdOf(MonsterVariant kind) => Find(kind).TraitId ?? "";
        public static string PrefixOf(MonsterVariant kind) => Find(kind).Prefix ?? "";
        public static int HpPercentOf(MonsterVariant kind) => kind == MonsterVariant.None ? 100 : Find(kind).HpPercent;

        static (MonsterVariant Kind, string TraitId, string Prefix, int HpPercent) Find(MonsterVariant kind)
        {
            foreach (var entry in All)
            {
                if (entry.Kind == kind)
                    return entry;
            }

            return default;
        }
    }

    public static class MonsterVariantRules
    {
        public static void ProcessTurnStart(BattleState state)
        {
            foreach (var combatant in state.Combatants)
            {
                var kind = MonsterVariantCatalog.Of(combatant);
                combatant.VariantHitPending = combatant.IsAlive
                    && kind is MonsterVariant.Flame or MonsterVariant.Frost or MonsterVariant.Stone;
                combatant.BountyTurnsLeft = kind == MonsterVariant.Gold
                    ? System.Math.Max(0, MonsterVariantCatalog.GoldTurnLimit - state.TurnNumber + 1)
                    : 0;
            }
        }

        /// <summary>磐石：每回合第一次受击伤害减半，结算在护甲之前。</summary>
        public static int ReduceFirstHit(CombatantState recipient, int damage)
        {
            if (damage <= 0 || recipient is not { VariantHitPending: true }
                || MonsterVariantCatalog.Of(recipient) != MonsterVariant.Stone)
                return damage;

            recipient.VariantHitPending = false;
            return System.Math.Max(1, damage * (100 - MonsterVariantCatalog.StoneReductionPercent) / 100);
        }

        /// <summary>赤焰、寒霜：每回合第一次真正打掉英雄生命时附带状态，挡住就没事。</summary>
        public static void OnDamageDealt(
            BattleState state, CombatantState actor, CombatantState recipient, List<BattleEvent> events)
        {
            if (actor is not { VariantHitPending: true } || !recipient.IsAlive || recipient.Team == actor.Team)
                return;

            switch (MonsterVariantCatalog.Of(actor))
            {
                case MonsterVariant.Flame:
                    actor.VariantHitPending = false;
                    StatusRules.ApplyStatus(state, recipient, StatusCatalog.Burn,
                        MonsterVariantCatalog.FlameBurnStacks, MonsterVariantCatalog.DebuffTurns, events);
                    break;
                case MonsterVariant.Frost:
                    actor.VariantHitPending = false;
                    StatusRules.ApplyStatus(state, recipient, StatusCatalog.Slow,
                        MonsterVariantCatalog.FrostSlowStacks, MonsterVariantCatalog.DebuffTurns, events);
                    break;
            }
        }

        public static void OnCharacterDied(BattleState state, CombatantState dead, List<BattleEvent> events)
        {
            if (dead.Team != TeamSide.Enemy)
                return;

            switch (MonsterVariantCatalog.Of(dead))
            {
                case MonsterVariant.Venom:
                    foreach (var hero in state.GetTeam(TeamSide.Player))
                    {
                        if (hero.IsAlive)
                            StatusRules.ApplyStatus(state, hero, StatusCatalog.Poison,
                                MonsterVariantCatalog.VenomPoisonStacks, MonsterVariantCatalog.DebuffTurns, events);
                    }

                    break;
                case MonsterVariant.Gold when state.TurnNumber <= MonsterVariantCatalog.GoldTurnLimit:
                    state.VariantGoldEarned += MonsterVariantCatalog.GoldReward;
                    break;
            }

            TryEnrageLastShadow(state, events);
        }

        /// <summary>暗影：同伴全部倒下后加速并变得更凶，先收拾它就不会触发。</summary>
        static void TryEnrageLastShadow(BattleState state, List<BattleEvent> events)
        {
            CombatantState last = null;
            foreach (var enemy in state.GetTeam(TeamSide.Enemy))
            {
                if (!enemy.IsAlive)
                    continue;
                if (last != null)
                    return;
                last = enemy;
            }

            if (last == null || last.VariantEnraged || MonsterVariantCatalog.Of(last) != MonsterVariant.Shadow)
                return;

            last.VariantEnraged = true;
            StatusRules.ApplyStatus(state, last, StatusCatalog.AttackUpPercent,
                MonsterVariantCatalog.ShadowAttackPercent, -1, events);
            StatusRules.ApplyStatus(state, last, StatusCatalog.SpeedUp, MonsterVariantCatalog.ShadowSpeed, -1, events);
        }
    }
}
