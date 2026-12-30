using System.Collections.Generic;
using Grimhand.Battle.Model;
using Grimhand.Battle.Rules;
using Grimhand.Battle.Status;
using Grimhand.Core;
using Grimhand.Expedition;
using Grimhand.Expedition.Model;
using NUnit.Framework;

namespace Grimhand.Battle.Tests
{
    public sealed class V012ReworkTests
    {
        static BattleState State(out CombatantState a, out CombatantState b, out CombatantState enemy)
        {
            var state = new BattleState();
            a = new CombatantState { Id = "a", Team = TeamSide.Player, Hp = 50, MaxHp = 50, CharacterDefinitionId = "char_knight" };
            b = new CombatantState { Id = "b", Team = TeamSide.Player, Hp = 50, MaxHp = 50, CharacterDefinitionId = "char_mage" };
            enemy = new CombatantState { Id = "e", Team = TeamSide.Enemy, Hp = 50, MaxHp = 50, CharacterDefinitionId = "char_goblin" };
            state.Combatants.Add(a);
            state.Combatants.Add(b);
            state.Combatants.Add(enemy);
            return state;
        }

        static void Card(BattleState state, int id, string definitionId, string owner)
        {
            var card = new CardInstanceState { InstanceId = id, DefinitionId = definitionId, OwnerCombatantId = owner };
            state.CardsById[id] = card;
        }

        [Test]
        public void OrderConditionsFollowTheActionBar()
        {
            var state = State(out _, out _, out _);
            Card(state, 1, "w_vanguard_strike", "a");
            Card(state, 2, "p_torch_relay", "b");
            Card(state, 3, "enemy_card", "e");
            Card(state, 4, "d_night_ambush", "b");
            Card(state, 5, "p_dusk_verdict", "b");
            var order = new List<ResolutionStep>
            {
                new("a", 1, 0), new("b", 2, 0), new("e", 3, 0), new("b", 4, 1), new("b", 5, 2)
            };

            foreach (var id in new[] { 1, 2, 4, 5 })
                Assert.IsTrue(OrderCardRules.IsSatisfied(state, order, id), $"card {id}");

            order.Reverse();
            foreach (var id in new[] { 1, 5 })
                Assert.IsFalse(OrderCardRules.IsSatisfied(state, order, id), $"card {id} reversed");
        }

        [Test]
        public void ClearAllDebuffsHandlesSeveralStacksOfTheSameStatus()
        {
            var target = new CombatantState { Id = "a", Hp = 10, MaxHp = 10 };
            for (var i = 0; i < 3; i++)
                target.Statuses.Add(new StatusInstance { StatusId = StatusCatalog.Poison, Stacks = 1, RemainingTurns = i + 1 });
            target.Statuses.Add(new StatusInstance { StatusId = StatusCatalog.Burn, Stacks = 2, RemainingTurns = 2 });

            Assert.DoesNotThrow(() => StatusRules.ClearAllDebuffs(target, new List<Grimhand.Battle.Events.BattleEvent>()));
            Assert.IsEmpty(target.Statuses);
        }

        [Test]
        public void OvertimeEndsStalemates()
        {
            var state = State(out var a, out var b, out var enemy);
            var events = new List<Grimhand.Battle.Events.BattleEvent>();
            state.TurnNumber = OvertimeRules.FirstOvertimeTurn - 1;
            OvertimeRules.ProcessTurnStart(state, events, new BattleRng(1));
            Assert.AreEqual(50, enemy.Hp);

            for (var turn = OvertimeRules.FirstOvertimeTurn; turn < OvertimeRules.FirstOvertimeTurn + 12; turn++)
            {
                state.TurnNumber = turn;
                OvertimeRules.ProcessTurnStart(state, events, new BattleRng(turn));
            }

            Assert.IsFalse(a.IsAlive || b.IsAlive || enemy.IsAlive);
        }

        [Test]
        public void FirstRunAlwaysReachesLevelTwo()
        {
            var progress = new CharacterMetaProgress { OutOfRunLevel = 1 };
            var run = new ExpeditionRunState { BattlesWon = 1, Map = new ExpeditionMapState { NodesCompleted = 3 } };
            MetaProgressionRules.GrantOutOfRunXp(progress, MetaProgressionRules.ComputeRunEndMetaXpGrant(run));
            Assert.AreEqual(2, progress.OutOfRunLevel);
        }

        [Test]
        public void BossVictoriesUnlockChaptersInOrder()
        {
            var meta = CampMetaState.CreateNewProfile();
            Assert.IsFalse(ChapterStartRules.IsUnlocked(meta, 2));
            Assert.IsFalse(ChapterStartRules.RecordBossVictory(meta, 7));
            Assert.IsTrue(ChapterStartRules.RecordBossVictory(meta, ExpeditionRegionRules.CaveBossLayer));
            Assert.IsTrue(ChapterStartRules.IsUnlocked(meta, 2));
            Assert.IsFalse(ChapterStartRules.IsUnlocked(meta, 3));
            Assert.IsTrue(ChapterStartRules.RecordBossVictory(meta, ExpeditionRegionRules.DungeonBossLayer));
            Assert.IsTrue(ChapterStartRules.IsUnlocked(meta, 3));
        }

        [Test]
        public void VictoryRecoveryRevivesTheFallenAndBossesFullyHeal()
        {
            var run = new ExpeditionRunState();
            run.Party.Add(new PartyMemberSnapshot { CharacterDefinitionId = "char_knight", Hp = 0, MaxHp = 100 });
            run.Party.Add(new PartyMemberSnapshot { CharacterDefinitionId = "char_mage", Hp = 50, MaxHp = 100 });
            ExpeditionRecoveryRules.ApplyVictoryRecovery(run, false);
            Assert.AreEqual(ExpeditionRecoveryRules.DownedReviveHpPercent, run.Party[0].Hp);
            Assert.AreEqual(50 + ExpeditionRecoveryRules.VictoryHealPercent, run.Party[1].Hp);
            ExpeditionRecoveryRules.ApplyVictoryRecovery(run, true);
            Assert.AreEqual(100, run.Party[0].Hp);
            Assert.AreEqual(100, run.Party[1].Hp);
        }
    }
}
