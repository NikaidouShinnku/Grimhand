using System;
using System.Collections.Generic;
using Grimhand.Battle.Effects;
using Grimhand.Battle.Events;
using Grimhand.Battle.Model;
using Grimhand.Core;

namespace Grimhand.Battle.Rules
{
    /// <summary>久战规则：第 25 回合起双方每回合失去生命，且逐回合加重，避免双方都打不动的死局。</summary>
    public static class OvertimeRules
    {
        public const int FirstOvertimeTurn = 25;
        public const int PercentPerTurn = 3;
        public const string Label = "深渊侵蚀";

        public static void ProcessTurnStart(BattleState state, List<BattleEvent> events, BattleRng rng)
        {
            if (state == null || state.TurnNumber < FirstOvertimeTurn
                || state.Config is { ManualEnemyIntentsOnly: true })
                return;

            var percent = (state.TurnNumber - FirstOvertimeTurn + 1) * PercentPerTurn;
            foreach (var combatant in state.Combatants.ToArray())
            {
                if (combatant == null || !combatant.IsAlive)
                    continue;

                DamageRules.ApplyPeriodicDamage(
                    state,
                    combatant,
                    Math.Max(1, combatant.MaxHp * percent / 100),
                    events,
                    Label,
                    rng: rng);
            }
        }
    }
}
