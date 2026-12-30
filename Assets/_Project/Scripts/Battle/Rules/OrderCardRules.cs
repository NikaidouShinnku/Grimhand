using System;
using System.Collections.Generic;
using Grimhand.Battle.Events;
using Grimhand.Battle.Model;
using Grimhand.Core;

namespace Grimhand.Battle.Rules
{
    public enum OrderCondition
    {
        None,
        /// <summary>先手：全场第一个行动。</summary>
        Opener,
        /// <summary>压轴：全场最后一个行动。</summary>
        Finisher,
        /// <summary>接力：上一个行动来自另一名队友。</summary>
        Relay,
        /// <summary>截击：上一个行动来自敌人。</summary>
        Intercept
    }

    /// <summary>顺序牌：行动条上的位置满足条件时，伤害、护甲与异常层数按百分比提高。</summary>
    public static class OrderCardRules
    {
        static readonly Dictionary<string, (OrderCondition condition, int bonusPercent)> Cards = new()
        {
            ["w_vanguard_strike"] = (OrderCondition.Opener, 100),
            ["w_rear_guard"] = (OrderCondition.Finisher, 60),
            ["p_dusk_verdict"] = (OrderCondition.Finisher, 100),
            ["p_torch_relay"] = (OrderCondition.Relay, 100),
            ["d_blood_relay"] = (OrderCondition.Relay, 60),
            ["d_night_ambush"] = (OrderCondition.Intercept, 100),
            ["v_ambush_fang"] = (OrderCondition.Intercept, 100),
            ["v_coiled_rest"] = (OrderCondition.Finisher, 100),
            ["l_first_omen"] = (OrderCondition.Opener, 100),
            ["l_soul_torch"] = (OrderCondition.Relay, 100),
            ["b_first_blood"] = (OrderCondition.Opener, 100),
            ["b_last_word"] = (OrderCondition.Finisher, 60)
        };

        public static bool IsOrderCard(string definitionId) =>
            !string.IsNullOrEmpty(definitionId) && Cards.ContainsKey(definitionId);

        public static OrderCondition GetCondition(string definitionId) =>
            !string.IsNullOrEmpty(definitionId) && Cards.TryGetValue(definitionId, out var rule)
                ? rule.condition
                : OrderCondition.None;

        public static string GetConditionName(OrderCondition condition) => condition switch
        {
            OrderCondition.Opener => "先手",
            OrderCondition.Finisher => "压轴",
            OrderCondition.Relay => "接力",
            OrderCondition.Intercept => "截击",
            _ => ""
        };

        /// <summary>在一份行动顺序里判断某张牌是否满足条件；规划阶段预览与正式结算共用。</summary>
        public static bool IsSatisfied(BattleState state, IReadOnlyList<ResolutionStep> order, int cardInstanceId)
        {
            var card = state?.GetCard(cardInstanceId);
            var condition = GetCondition(card?.DefinitionId);
            if (condition == OrderCondition.None || order == null)
                return false;

            var index = -1;
            for (var i = 0; i < order.Count; i++)
            {
                if (order[i].CardInstanceId == cardInstanceId)
                {
                    index = i;
                    break;
                }
            }

            if (index < 0)
                return false;

            switch (condition)
            {
                case OrderCondition.Opener:
                    return index == 0;
                case OrderCondition.Finisher:
                    return index == order.Count - 1;
                default:
                {
                    if (index == 0)
                        return false;

                    var self = state.GetCombatant(order[index].CombatantId);
                    var previous = state.GetCombatant(order[index - 1].CombatantId);
                    if (self == null || previous == null)
                        return false;

                    return condition == OrderCondition.Relay
                        ? previous.Team == self.Team && previous.Id != self.Id
                        : previous.Team != self.Team;
                }
            }
        }

        /// <summary>结算开始时按最终行动顺序记下哪些顺序牌会触发。</summary>
        public static void RecordTurnOrder(BattleState state, IReadOnlyList<ResolutionStep> order)
        {
            state.TriggeredOrderCardInstanceIds.Clear();
            if (order == null)
                return;

            foreach (var step in order)
            {
                if (IsSatisfied(state, order, step.CardInstanceId))
                    state.TriggeredOrderCardInstanceIds.Add(step.CardInstanceId);
            }
        }

        public static CardInstanceState Prepare(
            BattleState state,
            CombatantState actor,
            CardInstanceState card,
            List<BattleEvent> events)
        {
            if (state == null || card == null
                || !state.TriggeredOrderCardInstanceIds.Contains(card.InstanceId)
                || !Cards.TryGetValue(card.DefinitionId, out var rule))
                return card;

            events?.Add(new BattleEvent(
                BattleEventKind.ReactionTriggered,
                $"{GetConditionName(rule.condition)}：{card.DisplayName}")
            {
                CombatantId = actor?.Id ?? "",
                CardInstanceId = card.InstanceId
            });
            return ApplyBonus(card, rule.bonusPercent);
        }

        static CardInstanceState ApplyBonus(CardInstanceState card, int bonusPercent)
        {
            var copy = BerserkerRules.Clone(card);
            foreach (var action in copy.Actions)
            {
                switch (action.Type)
                {
                    case EffectActionType.DealDamage:
                    case EffectActionType.GainBlock:
                        action.Value = Scale(action.Value, bonusPercent);
                        break;
                    case EffectActionType.ApplyStatus:
                        action.Stacks = Scale(action.Stacks, bonusPercent);
                        break;
                }
            }

            return copy;
        }

        static int Scale(int value, int bonusPercent) =>
            (int)Math.Round(value * (100 + bonusPercent) / 100f, MidpointRounding.AwayFromZero);
    }
}
