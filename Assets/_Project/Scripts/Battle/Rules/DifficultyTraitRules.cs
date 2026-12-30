using System.Collections.Generic;
using Grimhand.Battle.Effects;
using Grimhand.Battle.Events;
using Grimhand.Battle.Model;
using Grimhand.Battle.Status;

namespace Grimhand.Battle.Rules
{
    /// <summary>深渊契约加在敌人身上的特性。</summary>
    public static class DifficultyTraitRules
    {
        public const string Ambush = "pact_ambush";
        public const string SecondWind = "pact_second_wind";

        public const int AmbushSpeed = 3;
        public const int SecondWindBlockPercent = 12;

        public static void OnBattleStart(BattleState state, List<BattleEvent> events)
        {
            foreach (var combatant in state.Combatants)
            {
                if (combatant.IsAlive && combatant.Traits.Contains(Ambush))
                    StatusRules.ApplyStatus(state, combatant, StatusCatalog.SpeedUp, AmbushSpeed, 1, events);
            }
        }

        public static void OnDamageTaken(BattleState state, CombatantState combatant, List<BattleEvent> events)
        {
            if (state == null || !combatant.IsAlive || combatant.SecondWindUsed
                || combatant.Hp * 2 >= combatant.MaxHp || !combatant.Traits.Contains(SecondWind))
                return;

            combatant.SecondWindUsed = true;
            var debuffs = new List<string>();
            foreach (var status in combatant.Statuses)
            {
                if (StatusRules.IsDebuffDefinition(StatusCatalog.Get(status.StatusId))
                    && !debuffs.Contains(status.StatusId))
                    debuffs.Add(status.StatusId);
            }

            foreach (var id in debuffs)
                StatusRules.RemoveAllStatus(combatant, id, events);
            DamageRules.ApplyBlock(combatant, combatant.MaxHp * SecondWindBlockPercent / 100, events, state);
        }
    }
}
