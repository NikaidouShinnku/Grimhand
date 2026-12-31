using System.Collections.Generic;
using System.Linq;
using Grimhand.Battle.Effects;
using Grimhand.Battle.Events;
using Grimhand.Battle.Model;
using Grimhand.Battle.Rules;
using Grimhand.Battle.Status;
using Grimhand.Core;
using Grimhand.Expedition;
using Grimhand.Expedition.Map;
using Grimhand.Expedition.Model;
using Grimhand.Persistence;
using NUnit.Framework;

namespace Grimhand.Battle.Tests
{
    public class MonsterVariantAndPactTests
    {
        static BattleConfig Encounter(params string[] ids)
        {
            var config = new BattleConfig();
            for (var i = 0; i < ids.Length; i++)
                config.Combatants.Add(new CombatantConfig
                {
                    Id = "e" + i, Team = TeamSide.Enemy, CharacterDefinitionId = ids[i], DisplayName = "怪物", MaxHp = 100
                });
            return config;
        }

        static int VariantCount(BattleConfig config) =>
            config.Combatants.Count(c => MonsterVariantCatalog.Of(c.Traits) != MonsterVariant.None);

        static CombatantState Unit(string id, TeamSide team, params string[] traits)
        {
            var unit = new CombatantState { Id = id, Team = team, MaxHp = 100, Hp = 100, Speed = 5 };
            unit.Traits.AddRange(traits);
            unit.VariantHitPending = traits.Length > 0;
            return unit;
        }

        static BattleState State(params CombatantState[] units)
        {
            var state = new BattleState { Config = new BattleConfig() };
            state.Combatants.AddRange(units);
            return state;
        }

        [TestCase("char_goblin")]
        [TestCase("char_slime")]
        [TestCase("char_skeleton")]
        [TestCase("char_skeleton_elite")]
        [TestCase("char_wraith")]
        [TestCase("char_wraith_elite")]
        [TestCase("char_ogre")]
        [TestCase("char_bat")]
        [TestCase("char_explosive_skull")]
        [TestCase("char_rat")]
        [TestCase("char_chain_wraith")]
        [TestCase("char_gargoyle")]
        [TestCase("char_spider_lady")]
        [TestCase("char_stone_golem")]
        [TestCase("char_seahorse_guard")]
        [TestCase("char_jellyfish_caster")]
        [TestCase("char_mermaid_warrior")]
        [TestCase("char_abyss_creature")]
        [TestCase("char_corrupted_crab")]
        [TestCase("char_phantom_captain")]
        public void EveryAllowedVariantHasItsOwnRepaintedParts(string id)
        {
            var visuals = UnityEditor.AssetDatabase.LoadAssetAtPath<Grimhand.Content.CharacterVisualCatalogSO>(
                "Assets/_Project/Data/CharacterVisualCatalog_Demo.asset");
            for (var kind = MonsterVariant.Flame; kind <= MonsterVariant.Shadow; kind++)
            {
                var allowed = MonsterVariantAssigner.Allows(id, kind);
                Assert.AreEqual(allowed, Presentation.Battle.MonsterVariantMaterials.Get(kind, visuals.GetPortrait(id)) != null,
                    id + " 立绘 " + kind);
                Assert.AreEqual(allowed, Presentation.Battle.MonsterVariantMaterials.Get(kind, visuals.GetCardPortrait(id)) != null,
                    id + " 头像 " + kind);
            }
        }

        [Test]
        public void VariantsDependOnlyOnBattleSeedAndNeverRepeatInOneFight()
        {
            for (var seed = 1; seed <= 300; seed++)
            {
                var a = Encounter("char_goblin", "char_goblin", "char_goblin");
                var b = Encounter("char_goblin", "char_goblin", "char_goblin");
                MonsterVariantAssigner.Apply(a, 40, false, seed, 0);
                MonsterVariantAssigner.Apply(b, 40, false, seed, 0);
                CollectionAssert.AreEqual(a.Combatants.Select(c => c.DisplayName), b.Combatants.Select(c => c.DisplayName));
                var kinds = a.Combatants.Select(c => MonsterVariantCatalog.Of(c.Traits))
                    .Where(k => k != MonsterVariant.None).ToList();
                Assert.AreEqual(kinds.Count, kinds.Distinct().Count());
                Assert.LessOrEqual(kinds.Count, 2);
                CollectionAssert.DoesNotContain(kinds, MonsterVariant.Venom);
            }
        }

        [Test]
        public void FirstLayerIsAlwaysPlainAndFirstPactGuaranteesAVariant()
        {
            var plain = 0;
            for (var seed = 1; seed <= 200; seed++)
            {
                var first = Encounter("char_goblin", "char_slime");
                MonsterVariantAssigner.Apply(first, 1, false, seed, DifficultyRules.MaxLevel);
                Assert.AreEqual(0, VariantCount(first));

                var normal = Encounter("char_goblin", "char_slime");
                MonsterVariantAssigner.Apply(normal, 3, false, seed, 0);
                if (VariantCount(normal) == 0)
                    plain++;

                var pact = Encounter("char_goblin", "char_slime");
                MonsterVariantAssigner.Apply(pact, 3, false, seed, DifficultyRules.VariantEverywhere);
                Assert.GreaterOrEqual(VariantCount(pact), 1);

                var elite = Encounter("char_ogre");
                MonsterVariantAssigner.Apply(elite, 12, true, seed, DifficultyRules.EliteVariants);
                Assert.AreEqual(1, VariantCount(elite));
                Assert.AreNotEqual(MonsterVariant.Shadow, MonsterVariantCatalog.Of(elite.Combatants[0].Traits));
            }

            Assert.Greater(plain, 60);
        }

        [Test]
        public void StoneHalvesOnlyTheFirstHitEachTurn()
        {
            var hero = Unit("h", TeamSide.Player);
            var stone = Unit("e", TeamSide.Enemy, MonsterVariantCatalog.Stone);
            var state = State(hero, stone);
            var events = new List<BattleEvent>();
            DamageRules.ApplyDamage(state, hero, stone, 20, CardType.Attack, events);
            Assert.AreEqual(90, stone.Hp);
            DamageRules.ApplyDamage(state, hero, stone, 20, CardType.Attack, events);
            Assert.AreEqual(70, stone.Hp);
            MonsterVariantRules.ProcessTurnStart(state);
            DamageRules.ApplyDamage(state, hero, stone, 20, CardType.Attack, events);
            Assert.AreEqual(60, stone.Hp);
        }

        [Test]
        public void FlameBurnsOncePerTurnAndABlockedHitDoesNothing()
        {
            var hero = Unit("h", TeamSide.Player);
            hero.Block = 10;
            var flame = Unit("e", TeamSide.Enemy, MonsterVariantCatalog.Flame);
            var state = State(hero, flame);
            var events = new List<BattleEvent>();
            DamageRules.ApplyDamage(state, flame, hero, 10, CardType.Attack, events);
            Assert.AreEqual(0, StatusRules.GetStatusStacks(hero, StatusCatalog.Burn));
            DamageRules.ApplyDamage(state, flame, hero, 10, CardType.Attack, events);
            DamageRules.ApplyDamage(state, flame, hero, 10, CardType.Attack, events);
            Assert.AreEqual(MonsterVariantCatalog.FlameBurnStacks, StatusRules.GetStatusStacks(hero, StatusCatalog.Burn));
        }

        [Test]
        public void VenomGoldAndShadowReactToDeaths()
        {
            var hero = Unit("h", TeamSide.Player);
            var venom = Unit("v", TeamSide.Enemy, MonsterVariantCatalog.Venom);
            var gold = Unit("g", TeamSide.Enemy, MonsterVariantCatalog.Gold);
            var shadow = Unit("s", TeamSide.Enemy, MonsterVariantCatalog.Shadow);
            var state = State(hero, venom, gold, shadow);
            var events = new List<BattleEvent>();
            venom.Hp = 0;
            MonsterVariantRules.OnCharacterDied(state, venom, events);
            Assert.AreEqual(MonsterVariantCatalog.VenomPoisonStacks, StatusRules.GetStatusStacks(hero, StatusCatalog.Poison));
            Assert.IsFalse(shadow.VariantEnraged);

            state.TurnNumber = MonsterVariantCatalog.GoldTurnLimit;
            gold.Hp = 0;
            MonsterVariantRules.OnCharacterDied(state, gold, events);
            Assert.AreEqual(MonsterVariantCatalog.GoldReward, state.VariantGoldEarned);
            Assert.IsTrue(shadow.VariantEnraged);
            Assert.AreEqual(MonsterVariantCatalog.ShadowAttackPercent,
                StatusRules.GetStatusStacks(shadow, StatusCatalog.AttackUpPercent));

            state.TurnNumber++;
            MonsterVariantRules.OnCharacterDied(state, gold, events);
            Assert.AreEqual(MonsterVariantCatalog.GoldReward, state.VariantGoldEarned);
        }

        [Test]
        public void BossEmbersTriggerOnceBelowHalfHealth()
        {
            var hero = Unit("h", TeamSide.Player);
            var boss = Unit("b", TeamSide.Enemy, DifficultyTraitRules.SecondWind);
            var state = State(hero, boss);
            var events = new List<BattleEvent>();
            StatusRules.ApplyStatus(state, boss, StatusCatalog.Poison, 5, 3, events);
            DamageRules.ApplyDamage(state, hero, boss, 60, CardType.Attack, events);
            Assert.AreEqual(0, StatusRules.GetStatusStacks(boss, StatusCatalog.Poison));
            Assert.Greater(boss.Block, 0);
            boss.Block = 0;
            DamageRules.ApplyDamage(state, hero, boss, 10, CardType.Attack, events);
            Assert.AreEqual(0, boss.Block);
        }

        [Test]
        public void ReturningBossIsASingleGateConnectedOnBothSides()
        {
            for (var seed = 1; seed <= 50; seed++)
            {
                var config = new ExpeditionConfig { ChapterLayerCount = ExpeditionRegionRules.FullLayerCount };
                config.CombatEncounters.Add(new BattleConfig());
                var map = ExpeditionMapGenerator.Generate(config, new ExpeditionRunState(), new BattleRng(seed));
                ExpeditionMapGenerator.ForceBossGate(map, DifficultyRules.ReturningBossLayer);
                var gate = map.GetLayer(DifficultyRules.ReturningBossLayer);
                Assert.IsTrue(gate.IsBoss);
                Assert.AreEqual(1, gate.Options.Count);
                Assert.AreEqual(
                    map.GetLayer(DifficultyRules.ReturningBossLayer + 1).Options.Count, gate.Options[0].NextIndices.Count);
                foreach (var option in map.GetLayer(DifficultyRules.ReturningBossLayer - 1).Options)
                    CollectionAssert.AreEqual(new[] { 0 }, option.NextIndices);
            }
        }

        [Test]
        public void BrokenAltarAllowsTwoKindsButKeepsThemUsable()
        {
            var run = new ExpeditionRunState
            {
                Difficulty = DifficultyRules.BrokenAltars, CardAltar = new ExpeditionCardAltarState()
            };
            Assert.AreEqual(2, DifficultyRules.RemainingAltarServices(run));
            DifficultyRules.MarkAltarService(run, AltarService.Upgrade);
            DifficultyRules.MarkAltarService(run, AltarService.Upgrade);
            Assert.AreEqual(1, DifficultyRules.RemainingAltarServices(run));
            DifficultyRules.MarkAltarService(run, AltarService.Rest);
            Assert.IsTrue(DifficultyRules.CanUseAltarService(run, AltarService.Upgrade));
            Assert.IsFalse(DifficultyRules.CanUseAltarService(run, AltarService.Engrave));
            Assert.IsFalse(CardEngravingRules.CanOfferEngraving(run, out _));
            run.Difficulty = 0;
            Assert.IsTrue(DifficultyRules.CanUseAltarService(run, AltarService.Engrave));
        }

        [Test]
        public void OnlyAFullClearAtTheHighestPactUnlocksTheNext()
        {
            var meta = CampMetaState.CreateNewProfile();
            var run = new ExpeditionRunState { LastBattleWasBoss = true, LastBattleFloor = ExpeditionRegionRules.CaveBossLayer };
            DifficultyRules.RecordClear(run, meta);
            Assert.AreEqual(0, meta.DifficultyUnlocked);

            run.LastBattleFloor = ExpeditionRegionRules.AbyssBossLayer;
            DifficultyRules.RecordClear(run, meta);
            Assert.AreEqual(1, meta.DifficultyUnlocked);
            Assert.AreEqual(1, run.NewlyUnlockedDifficulty);

            DifficultyRules.RecordClear(run, meta);
            Assert.AreEqual(1, meta.DifficultyUnlocked, "低等级通关不再解锁");

            run.Difficulty = 1;
            run.MapStartLayer = ExpeditionRegionRules.AbyssStartLayer;
            DifficultyRules.RecordClear(run, meta);
            Assert.AreEqual(1, meta.DifficultyUnlocked, "从中途出发不算通关");
        }

        [Test]
        public void WoundsRaiseTheMaxHpPenaltyOnlyForFallenHeroes()
        {
            var run = new ExpeditionRunState { Difficulty = DifficultyRules.LastingWounds };
            run.Party.Add(new PartyMemberSnapshot { CharacterDefinitionId = "char_knight", MaxHp = 50, Hp = 0 });
            run.Party.Add(new PartyMemberSnapshot { CharacterDefinitionId = "char_mage", MaxHp = 50, Hp = 1 });
            DifficultyRules.ApplyWounds(run);
            Assert.AreEqual(5, run.Party[0].MaxHpPenalty);
            Assert.AreEqual(0, run.Party[1].MaxHpPenalty);
        }

        [Test]
        public void PactProgressIsSavedSignedAndOldSavesStillVerify()
        {
            var profile = new PlayerProfileState { Meta = CampMetaState.CreateNewProfile() };
            profile.Meta.DifficultyUnlocked = 4;
            profile.Meta.DifficultySelected = 2;
            var dto = SaveDataMapper.ToDto(profile);
            SaveIntegrity.ApplyHash(dto);
            Assert.IsTrue(SaveIntegrity.Verify(dto));
            var restored = SaveDataMapper.FromDto(dto);
            Assert.AreEqual(4, restored.Meta.DifficultyUnlocked);
            Assert.AreEqual(2, restored.Meta.DifficultySelected);
            dto.difficultyUnlocked = 9;
            Assert.IsFalse(SaveIntegrity.Verify(dto));

            dto.saveVersion = 9;
            SaveIntegrity.ApplyHash(dto);
            var signature = dto.integrityHash;
            dto.difficultyUnlocked = 0;
            dto.difficultySelected = 0;
            SaveIntegrity.ApplyHash(dto);
            Assert.AreEqual(signature, dto.integrityHash, "v9 签名不包含新字段");
            Assert.AreEqual(0, SaveDataMapper.FromDto(dto).Meta.DifficultyUnlocked);
        }

        [Test]
        public void CarriedGoldGrowsTenPercentPerPact()
        {
            Assert.AreEqual(200, DifficultyRules.ScaleCarriedGold(200, 0));
            Assert.AreEqual(260, DifficultyRules.ScaleCarriedGold(200, 3));
        }

        [Test]
        public void AmbushSpeedLastsExactlyTheFirstTurn()
        {
            var config = Encounter("char_goblin");
            config.Combatants[0].Speed = 5;
            config.Combatants.Add(new CombatantConfig { Id = "h", Team = TeamSide.Player, CharacterDefinitionId = "char_knight", MaxHp = 50, Speed = 5 });
            DifficultyRules.ApplyToBattle(config, DifficultyRules.EliteAmbush, isElite: true, isBoss: false);
            var engine = new BattleEngine(config);
            engine.StartBattle();
            var enemy = engine.State.GetCombatant("e0");
            Assert.AreEqual(8, StatusRules.GetEffectiveSpeed(engine.State, enemy));
            engine.SkipPlayerTurn();
            engine.FlushPendingEndOfTurn();
            Assert.AreEqual(2, engine.State.TurnNumber);
            Assert.AreEqual(5, StatusRules.GetEffectiveSpeed(engine.State, enemy));
        }

        [Test]
        public void RunDifficultyAndAltarUseSurviveSaveAndCopy()
        {
            var run = new ExpeditionRunState { Difficulty = 7, CardAltar = new ExpeditionCardAltarState { SourceLayer = 5 } };
            DifficultyRules.MarkAltarService(run, AltarService.Rest);
            var config = new ExpeditionConfig();
            config.CombatEncounters.Add(new BattleConfig());
            Assert.IsTrue(ExpeditionRunSaveCodec.TryDeserialize(
                ExpeditionRunSaveCodec.Serialize(run, 1), config, out var loaded, out _));
            Assert.AreEqual(7, loaded.Difficulty);
            Assert.AreEqual(AltarService.Rest, loaded.CardAltar.UsedServices);
        }
    }
}
