using Grimhand.Core;
using Grimhand.Expedition;
using NUnit.Framework;

namespace Grimhand.Tests.Battle
{
    public class MonsterEncounterCatalogTests
    {
        [Test]
        public void Roll_ReturnsEncounterInFloorRange()
        {
            var rng = new BattleRng(42);
            var id = MonsterEncounterCatalog.Roll(3, isElite: false, rng);
            var def = MonsterEncounterCatalog.GetById(id);
            Assert.NotNull(def);
            Assert.IsFalse(def.IsElite);
            Assert.LessOrEqual(def.MinFloor, 3);
            Assert.GreaterOrEqual(def.MaxFloor, 3);
        }

        [Test]
        public void Roll_EliteOgreOnlyAfterFloor10()
        {
            var rng = new BattleRng(99);
            var foundOgre = false;
            for (var i = 0; i < 50; i++)
            {
                var id = MonsterEncounterCatalog.Roll(12, isElite: true, rng);
                if (id == MonsterEncounterCatalog.EliteOgreSolo)
                    foundOgre = true;
            }

            Assert.IsTrue(foundOgre);
        }
        [Test]
        public void Roll_DungeonEncounterAtLayer25()
        {
            var rng = new BattleRng(7);
            var id = MonsterEncounterCatalog.Roll(25, isElite: false, rng);
            var def = MonsterEncounterCatalog.GetById(id);
            Assert.NotNull(def);
            Assert.GreaterOrEqual(def.MinFloor, ExpeditionRegionRules.DungeonStartLayer);
            Assert.LessOrEqual(def.MinFloor, 25);
            Assert.GreaterOrEqual(def.MaxFloor, 25);
        }

        [Test]
        public void Roll_AbyssEncounterAtLayer45()
        {
            var rng = new BattleRng(11);
            var id = MonsterEncounterCatalog.Roll(40, isElite: false, rng);
            var def = MonsterEncounterCatalog.GetById(id);
            Assert.NotNull(def);
            var threat = ExpeditionRegionRules.ToThreatFloor(40);
            Assert.GreaterOrEqual(def.MinFloor, ExpeditionRegionRules.ToThreatFloor(ExpeditionRegionRules.AbyssStartLayer));
            Assert.LessOrEqual(def.MinFloor, threat);
            Assert.GreaterOrEqual(def.MaxFloor, threat);
        }

        [Test]
        public void ApplyMapStartLayer_AbyssUsesFullMap()
        {
            var config = new Grimhand.Expedition.Model.ExpeditionConfig();
            ExpeditionRegionRules.ApplyMapStartLayer(config, 41);
            Assert.AreEqual(45, config.ChapterLayerCount);
            Assert.AreEqual(44, config.TargetBattleCount);
            Assert.AreEqual(31, config.MapStartLayer);
        }

        [Test]
        public void ApplyMapStartLayer_DungeonUsesFullMap()
        {
            var config = new Grimhand.Expedition.Model.ExpeditionConfig();
            ExpeditionRegionRules.ApplyMapStartLayer(config, 21);
            Assert.AreEqual(45, config.ChapterLayerCount);
            Assert.AreEqual(44, config.TargetBattleCount);
            Assert.AreEqual(16, config.MapStartLayer);
        }
    }
}
