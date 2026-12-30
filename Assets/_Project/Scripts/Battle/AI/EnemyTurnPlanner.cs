using System.Collections.Generic;
using Grimhand.Battle.Model;
using Grimhand.Battle.Rules;
using Grimhand.Core;

namespace Grimhand.Battle.AI
{
    public sealed class EnemyTurnPlanResult
    {
        public BattlePlan Plan { get; } = new();
        public List<EnemyIntentSlot> Intents { get; } = new();
    }

    public static class EnemyTurnPlanner
    {
        public static EnemyTurnPlanResult PrepareEnemyTurn(BattleState state, BattleRng rng, int? energyBudget = null)
        {
            var result = new EnemyTurnPlanResult();
            var budget = energyBudget ?? ResolveEnemyEnergyBudget(state);
            var spent = 0;

            var candidates = new List<CardInstanceState>();
            foreach (var card in state.EnemyHand)
            {
                if (!card.IsUsable)
                    continue;

                var ownerId = PositionRules.GetOwnerCombatantId(state, card);
                var owner = ownerId != null ? state.GetCombatant(ownerId) : null;
                if (owner == null || owner.Team != TeamSide.Enemy || !owner.IsAlive)
                    continue;

                if (!CardRules.CardHasPlayableTargets(state, card, owner))
                    continue;

                candidates.Add(card);
            }

            candidates.Sort((a, b) =>
            {
                var ownerA = state.GetCombatant(PositionRules.GetOwnerCombatantId(state, a) ?? "");
                var ownerB = state.GetCombatant(PositionRules.GetOwnerCombatantId(state, b) ?? "");
                var costCmp = MinionTraitRules.GetAdjustedCardCost(state, ownerA, a)
                    .CompareTo(MinionTraitRules.GetAdjustedCardCost(state, ownerB, b));
                if (costCmp != 0)
                    return costCmp;

                var nameCmp = string.Compare(a.DisplayName, b.DisplayName, System.StringComparison.Ordinal);
                return nameCmp != 0 ? nameCmp : a.InstanceId.CompareTo(b.InstanceId);
            });

            // Budget search: greedy 1+2 would waste a point when 2+2 is available.
            // Keep the existing sorted order to make equal-budget choices deterministic.
            var combinations = new Dictionary<int, List<int>> { [0] = new List<int>() };
            foreach (var card in candidates)
            {
                var ownerId = PositionRules.GetOwnerCombatantId(state, card);
                var owner = ownerId != null ? state.GetCombatant(ownerId) : null;
                var cost = System.Math.Max(0, MinionTraitRules.GetAdjustedCardCost(state, owner, card));
                var previous = new List<KeyValuePair<int, List<int>>>(combinations);
                foreach (var entry in previous)
                {
                    var total = entry.Key + cost;
                    if (total > budget || (cost > 0 && combinations.ContainsKey(total)))
                        continue;
                    var queue = new List<int>(entry.Value) { card.InstanceId };
                    combinations[total] = queue;
                }
            }

            foreach (var total in combinations.Keys)
                spent = System.Math.Max(spent, total);
            result.Plan.PlayQueue.AddRange(combinations[spent]);

            result.Plan.EnergySpent = spent;

            for (var i = 0; i < result.Plan.PlayQueue.Count; i++)
            {
                var cardId = result.Plan.PlayQueue[i];
                var card = state.GetCard(cardId);
                if (card == null)
                    continue;

                var ownerId = PositionRules.GetOwnerCombatantId(state, card);
                var hidden = ShouldHideIntent(
                    result.Plan.PlayQueue.Count, i, rng, state.Config?.ExtraHiddenIntents == true);

                result.Intents.Add(new EnemyIntentSlot
                {
                    CardInstanceId = cardId,
                    OwnerCombatantId = ownerId ?? "",
                    IsHidden = hidden,
                    OrderIndex = i
                });
            }

            SortIntentsByResolutionSpeed(state, result, rng);

            return result;
        }

        static void SortIntentsByResolutionSpeed(BattleState state, EnemyTurnPlanResult result, BattleRng rng)
        {
            if (result.Intents.Count <= 1)
                return;

            var steps = SpeedResolver.BuildResolutionOrder(state, new BattlePlan(), result.Plan, rng.Copy());
            var orderByCard = new Dictionary<int, int>();
            for (var i = 0; i < steps.Count; i++)
            {
                if (!orderByCard.ContainsKey(steps[i].CardInstanceId))
                    orderByCard[steps[i].CardInstanceId] = i;
            }

            result.Intents.Sort((a, b) =>
            {
                var orderA = orderByCard.TryGetValue(a.CardInstanceId, out var ia) ? ia : int.MaxValue;
                var orderB = orderByCard.TryGetValue(b.CardInstanceId, out var ib) ? ib : int.MaxValue;
                var cmp = orderA.CompareTo(orderB);
                return cmp != 0 ? cmp : a.OrderIndex.CompareTo(b.OrderIndex);
            });

            for (var i = 0; i < result.Intents.Count; i++)
                result.Intents[i].OrderIndex = i;
        }

        static int ResolveEnemyEnergyBudget(BattleState state)
        {
            var config = state.Config;
            var budget = EnergyRules.DefaultTurnRegen;
            if (config != null)
            {
                if (config.EnemyTurnEnergyBudget > 0)
                    budget = config.EnemyTurnEnergyBudget;
                else if (config.TurnStartEnergyRegen > 0)
                    budget = config.TurnStartEnergyRegen;
            }

            var penalty = state.PendingEnemyEnergyRegenPenaltyNextTurn;
            state.PendingEnemyEnergyRegenPenaltyNextTurn = 0;
            return System.Math.Max(0, budget - penalty);
        }

        static bool ShouldHideIntent(int totalCards, int index, BattleRng rng, bool extra)
        {
            if (extra)
                return totalCards >= 2 && index == 1 || totalCards >= 3 && index == 2;

            if (totalCards < 3)
                return false;

            if (index == 1)
                return true;

            return totalCards >= 4 && index == 2 && rng.NextInt(0, 2) == 0;
        }
    }
}
