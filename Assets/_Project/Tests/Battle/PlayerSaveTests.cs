using System;
using System.IO;
using Grimhand.Expedition;
using Grimhand.Expedition.Model;
using Grimhand.Persistence;
using NUnit.Framework;

namespace Grimhand.Battle.Tests
{
    public class PlayerSaveTests
    {
        SaveValidationContext _context;
        string _tempDir;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "GrimhandSaveTests", Guid.NewGuid().ToString("N"));
            _context = BuildPermissiveContext();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        [Test]
        public void RoundTrip_PreservesCodexProgress()
        {
            var storage = new LocalFileSaveStorage(_tempDir);
            var service = new SaveService(storage, _context);
            var profile = CreateSampleProfile();
            profile.Codex.SeenEnemyIds.Add("char_goblin");
            profile.Codex.SeenEnemyCardIds.Add("m_goblin_slash");
            profile.Codex.SeenRelicIds.Add("relic_demo");

            Assert.IsTrue(service.TrySave(profile, out var saveError), saveError);

            var loaded = service.LoadOrCreate(() => throw new InvalidOperationException("不应创建新档"));
            Assert.IsTrue(loaded.Profile.Codex.SeenEnemyIds.Contains("char_goblin"));
            Assert.IsTrue(loaded.Profile.Codex.SeenEnemyCardIds.Contains("m_goblin_slash"));
            Assert.IsTrue(loaded.Profile.Codex.SeenRelicIds.Contains("relic_demo"));
        }

        [Test]
        public void RoundTrip_PreservesMetaRosterAndCollection()
        {
            var storage = new LocalFileSaveStorage(_tempDir);
            var service = new SaveService(storage, _context);
            var profile = CreateSampleProfile();

            Assert.IsTrue(service.TrySave(profile, out var saveError), saveError);

            var loaded = service.LoadOrCreate(() => throw new InvalidOperationException("不应创建新档"));
            Assert.AreEqual(SaveLoadSource.Primary, loaded.Source);
            Assert.AreEqual(42, loaded.Profile.AccountGold);
            Assert.AreEqual(profile.CollectionCapacity, loaded.Profile.CollectionCapacity);
            Assert.AreEqual(2, loaded.Profile.Collection.Count);
            Assert.AreEqual(1, loaded.Profile.Meta.GetOrCreate(TalentCatalog.KnightId).OutOfRunLevel);
            Assert.AreEqual("card_a", loaded.Profile.Roster.Members[0].DeckCardIds[0]);
        }

        [Test]
        public void TamperedPrimary_FallsBackToBackup()
        {
            var storage = new LocalFileSaveStorage(_tempDir);
            var service = new SaveService(storage, _context);
            var profile = CreateSampleProfile();
            Assert.IsTrue(service.TrySave(profile, out _));

            // A backup holds the previous successful save, not the first save itself.
            profile.AccountGold = 43;
            Assert.IsTrue(service.TrySave(profile, out _));

            var original = File.ReadAllText(storage.PrimaryPath);
            var tampered = original.Replace("\"accountGold\": 43", "\"accountGold\": 999999");
            Assert.AreNotEqual(original, tampered, "Test must actually tamper with the primary save.");
            File.WriteAllText(storage.PrimaryPath, tampered);

            var loaded = service.LoadOrCreate(CreateSampleProfile);
            Assert.AreEqual(SaveLoadSource.Backup, loaded.Source);
            Assert.AreEqual(42, loaded.Profile.AccountGold);
        }

        [Test]
        public void CampCollectionRules_BlocksExpeditionWhenOverCapacity()
        {
            var collection = new CampCollectionState();
            collection.TryAddEntry("card_a");
            collection.TryAddEntry("card_b");
            collection.TryAddEntry("card_c");

            Assert.IsTrue(CampCollectionRules.BlocksExpeditionStart(collection, capacity: 2));
            Assert.IsFalse(CampCollectionRules.BlocksExpeditionStart(collection, capacity: 3));
            Assert.IsTrue(CampCollectionRules.BlocksShopCardPack(collection, capacity: 2));
        }

        [Test]
        public void RoundTrip_PreservesActiveRunSnapshot()
        {
            var storage = new LocalFileSaveStorage(_tempDir);
            var service = new SaveService(storage, _context);
            var profile = CreateSampleProfile();
            profile.ActiveRun = new ActiveRunSnapshot
            {
                MapStartLayer = 21,
                RunSeed = 12345,
                RngState = 99,
                MetaGoldSyncedRunGold = 10,
                RunJson = "{\"version\":1,\"phase\":1,\"battlesWon\":0}"
            };

            Assert.IsTrue(service.TrySave(profile, out var saveError), saveError);

            var loaded = service.LoadOrCreate(() => throw new InvalidOperationException("不应创建新档"));
            Assert.IsTrue(loaded.Profile.HasActiveRun);
            Assert.AreEqual(21, loaded.Profile.ActiveRun.MapStartLayer);
            Assert.AreEqual(12345, loaded.Profile.ActiveRun.RunSeed);
            Assert.AreEqual(99ul, loaded.Profile.ActiveRun.RngState);
            Assert.AreEqual(10, loaded.Profile.ActiveRun.MetaGoldSyncedRunGold);
        }

        [Test]
        public void MetaEconomySync_AddsOnlyRunGoldGainsToAccountGold()
        {
            var profile = CreateSampleProfile();
            profile.AccountGold = 100;
            profile.ActiveRun = new ActiveRunSnapshot { MetaGoldSyncedRunGold = 5 };
            var run = new ExpeditionRunState { Gold = 12, TotalGoldGained = 12 };

            MetaEconomySync.SyncMetaGoldFromRun(profile, run);

            Assert.AreEqual(107, profile.AccountGold);
            Assert.AreEqual(12, profile.ActiveRun.MetaGoldSyncedRunGold);

            // 花掉 4 金币不影响入账，之后再赚到的 5 金币照常入账。
            run.Gold = 8;
            MetaEconomySync.SyncMetaGoldFromRun(profile, run);
            Assert.AreEqual(107, profile.AccountGold);

            run.Gold = 13;
            run.TotalGoldGained = 17;
            MetaEconomySync.SyncMetaGoldFromRun(profile, run);
            Assert.AreEqual(112, profile.AccountGold);
        }

        [Test]
        public void RunSettlementRules_GrantsBaseAndPerLayerXp()
        {
            var meta = CampMetaState.CreateNewProfile();
            var run = new ExpeditionRunState();
            run.Party.Add(new PartyMemberSnapshot { CharacterDefinitionId = TalentCatalog.KnightId });
            run.Map = new ExpeditionMapState { NodesCompleted = 4 };

            RunSettlementRules.ApplyRunEndMetaRewards(run, meta);

            // 保底 70 + 4 层 × 10 = 110：升到 2 级（100），余 10。
            Assert.AreEqual(2, meta.GetOrCreate(TalentCatalog.KnightId).OutOfRunLevel);
            Assert.AreEqual(10, meta.GetOrCreate(TalentCatalog.KnightId).OutOfRunXp);
        }

        [Test]
        public void CreateNewProfile_StartsAtLevelOne()
        {
            var meta = CampMetaState.CreateNewProfile();
            foreach (var characterId in TalentCatalog.PlayableCharacterIds)
                Assert.AreEqual(1, meta.GetOrCreate(characterId).OutOfRunLevel);
        }

        [Test]
        public void RunSettlementRules_AutoLevelsWhenEnoughXp()
        {
            var meta = CampMetaState.CreateNewProfile();
            var progress = meta.GetOrCreate(TalentCatalog.KnightId);
            progress.OutOfRunXp = 90;
            var run = new ExpeditionRunState();
            run.Party.Add(new PartyMemberSnapshot { CharacterDefinitionId = TalentCatalog.KnightId });
            run.Map = new ExpeditionMapState { NodesCompleted = 2 };

            RunSettlementRules.ApplyRunEndMetaRewards(run, meta);

            Assert.AreEqual(2, progress.OutOfRunLevel);
            Assert.AreEqual(80, progress.OutOfRunXp);
        }

        [Test]
        public void RunSettlement_ChapterStartDoesNotCountSkippedLayers()
        {
            var run = new ExpeditionRunState
            {
                MapStartLayer = ExpeditionRegionRules.DungeonStartLayer,
                BattlesWon = 2,
                Map = new ExpeditionMapState { NodesCompleted = ExpeditionRegionRules.DungeonStartLayer + 2 }
            };
            Assert.AreEqual(
                MetaProgressionRules.MetaXpRunBase + 3 * MetaProgressionRules.MetaXpPerCompletedLayer,
                MetaProgressionRules.ComputeRunEndMetaXpGrant(run));
        }

        static PlayerProfileState CreateSampleProfile()
        {
            var profile = new PlayerProfileState
            {
                AccountGold = 42,
                CollectionCapacity = CampCollectionState.DefaultCapacity
            };
            profile.Collection.TryAddEntry("card_a");
            profile.Collection.TryAddEntry("card_b");

            profile.Meta.GetOrCreate(TalentCatalog.KnightId).OutOfRunLevel = 1;
            profile.Meta.GetOrCreate(TalentCatalog.KnightId).SelectedSlot1TalentId = "talent_knight_s1_lv1";

            var member = new CampMemberLoadout
            {
                CharacterDefinitionId = TalentCatalog.KnightId,
                DisplayName = "Knight"
            };
            member.DeckCardIds.Add("card_a");
            while (member.DeckCardIds.Count < CampRosterState.DeckSize)
                member.DeckCardIds.Add("");

            profile.Roster.Members.Add(member);
            while (profile.Roster.Members.Count < CampRosterState.PartySize)
                profile.Roster.Members.Add(new CampMemberLoadout());

            return profile;
        }

        static SaveValidationContext BuildPermissiveContext()
        {
            var context = new SaveValidationContext();
            context.ValidCardIds.Add("card_a");
            context.ValidCardIds.Add("card_b");
            context.ValidCardIds.Add("card_c");
            context.CardOwnerById["card_a"] = TalentCatalog.KnightId;
            context.CardOwnerById["card_b"] = TalentCatalog.KnightId;
            context.CardOwnerById["card_c"] = TalentCatalog.KnightId;

            foreach (var talent in TalentCatalog.GetAll())
            {
                if (!string.IsNullOrEmpty(talent.Id))
                    context.ValidTalentIds.Add(talent.Id);
            }

            return context;
        }
    }
}
