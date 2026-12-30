using System.Collections.Generic;
using Grimhand.Battle.Effects;
using Grimhand.Battle.Events;
using Grimhand.Battle.Model;
using Grimhand.Battle.V09;
using Grimhand.Core;

namespace Grimhand.Battle.Rules
{
    public static class CombatantDeathRules
    {
        public static void OnCharacterDied(
            BattleState state,
            CombatantState combatant,
            List<BattleEvent> events,
            BattleRng rng = null)
        {
            if (combatant == null)
                return;

            state.AchievementTelemetry.Died(state, combatant);
            BerserkerRules.Died(state, combatant);

            MinionTraitRules.OnCharacterDied(state, combatant, events);
            MonsterVariantRules.OnCharacterDied(state, combatant, events);
            V09BossMechanicsRules.OnCharacterDied(state, combatant, events, rng);
            TalentBattleRules.OnCharacterDied(state, combatant, events);
            V09NewMechanicsRules.OnConstrictTargetDied(state, combatant, events);
            V09NewMechanicsRules.OnConstrictCasterDied(state, combatant, events);

            var polluted = 0;
            foreach (var card in state.CardsById.Values)
            {
                if (!IsCardOwnedByCombatant(card, combatant) || !card.IsUsable)
                    continue;

                card.IsUsable = false;
                card.DisabledByDeath = true;
                polluted++;
            }

            events.Add(new BattleEvent(BattleEventKind.DeckPolluted, combatant.DisplayName)
            {
                CombatantId = combatant.Id,
                Amount = polluted
            });

            RelicBattleRules.RefreshAllDerivedStats(state);
            // 仅清除指向死者的锁定；换位不改变已锁定目标
            TargetRules.RefreshResolutionTargetsAfterTargetDeath(state, rng);
        }

        public static void RestoreUsableCards(BattleState state, CombatantState combatant)
        {
            if (state == null || combatant == null)
                return;

            foreach (var card in state.CardsById.Values)
            {
                if (!IsCardOwnedByCombatant(card, combatant) || !card.DisabledByDeath)
                    continue;

                card.DisabledByDeath = false;
                card.IsUsable = !CardRules.IsCurseCard(card)
                    && !CardRules.HasEngravingLock(card)
                    && !state.GetExhaustPile(combatant.Team).Contains(card);
            }
        }

        static bool IsCardOwnedByCombatant(CardInstanceState card, CombatantState combatant)
        {
            if (card == null || combatant == null)
                return false;

            if (!string.IsNullOrEmpty(card.OwnerCombatantId))
                return card.OwnerCombatantId == combatant.Id;

            return card.OwnerCharacterId == combatant.CharacterDefinitionId;
        }
    }
}
