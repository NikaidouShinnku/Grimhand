using System.Collections.Generic;
using Grimhand.Battle.Model;
using Grimhand.Expedition;
using Grimhand.Expedition.Map;
using Grimhand.Expedition.Model;
using NUnit.Framework;

namespace Grimhand.Battle.Tests
{
    public class ExpeditionMapGeneratorTests
    {
        const int Seeds = 200;

        static ExpeditionMapState Generate(int seed, int layers = ExpeditionRegionRules.FullLayerCount)
        {
            var config = new ExpeditionConfig { ChapterLayerCount = layers, RunSeed = seed };
            config.CombatEncounters.Add(new BattleConfig());
            return ExpeditionMapGenerator.Generate(config, new ExpeditionRunState(), new Core.BattleRng(seed));
        }

        static bool IsFight(ExpeditionMapOption option) =>
            option.NodeType is ExpeditionNodeType.Combat or ExpeditionNodeType.Elite or ExpeditionNodeType.Boss;

        [Test]
        public void ShortMap_StartsWithCombatAndEndsWithBoss()
        {
            var map = Generate(42, 10);
            Assert.AreEqual(10, map.Layers.Count);
            foreach (var option in map.Layers[0].Options)
                Assert.AreEqual(ExpeditionNodeType.Combat, option.NodeType);
            Assert.IsTrue(map.Layers[9].IsBoss);
            Assert.AreEqual(1, map.Layers[9].Options.Count);
        }

        [Test]
        public void EveryChapterEndsWithASingleBossRoom()
        {
            var map = Generate(123);
            Assert.AreEqual(ExpeditionRegionRules.FullLayerCount, map.Layers.Count);
            for (var chapter = 1; chapter <= ExpeditionRegionRules.ChapterCount; chapter++)
            {
                var row = map.GetLayer(chapter * ExpeditionRegionRules.LayersPerChapter);
                Assert.IsTrue(row.IsBoss);
                Assert.AreEqual(1, row.Options.Count);
                Assert.AreEqual(ExpeditionNodeType.Boss, row.Options[0].NodeType);

                foreach (var option in map.GetLayer(row.LayerNumber - 1).Options)
                    Assert.AreEqual(ExpeditionNodeType.Shrine, option.NodeType, "Boss 前一层固定是营火祭坛");
            }
        }

        [Test]
        public void EveryNodeIsReachableAndLeadsForwardWithoutCrossingPaths()
        {
            for (var seed = 1; seed <= Seeds; seed++)
            {
                var map = Generate(seed);
                for (var i = 0; i + 1 < map.Layers.Count; i++)
                {
                    var row = map.Layers[i];
                    var next = map.Layers[i + 1];
                    if (row.IsBoss)
                        continue;

                    var reached = new HashSet<int>();
                    var highest = 0;
                    foreach (var option in row.Options)
                    {
                        Assert.IsNotEmpty(option.NextIndices, $"seed {seed} layer {row.LayerNumber} dead end");
                        Assert.LessOrEqual(option.NextIndices.Count, ExpeditionMapGenerator.ColumnCount);
                        var lowest = int.MaxValue;
                        foreach (var index in option.NextIndices)
                        {
                            Assert.Less(index, next.Options.Count);
                            reached.Add(index);
                            lowest = System.Math.Min(lowest, index);
                        }

                        Assert.GreaterOrEqual(lowest, highest, $"seed {seed} layer {row.LayerNumber} crossing");
                        foreach (var index in option.NextIndices)
                            highest = System.Math.Max(highest, index);
                    }

                    Assert.AreEqual(next.Options.Count, reached.Count, $"seed {seed} layer {next.LayerNumber} orphan");
                }
            }
        }

        [Test]
        public void NoRouteCanAvoidFighting()
        {
            for (var seed = 1; seed <= Seeds; seed++)
            {
                var map = Generate(seed);
                for (var i = 0; i + 1 < map.Layers.Count; i++)
                {
                    foreach (var option in map.Layers[i].Options)
                    {
                        if (IsFight(option))
                            continue;

                        foreach (var index in option.NextIndices)
                            Assert.IsTrue(
                                IsFight(map.Layers[i + 1].Options[index]),
                                $"seed {seed}: two peaceful nodes in a row at layer {map.Layers[i].LayerNumber}");
                    }
                }
            }
        }

        [Test]
        public void EveryChapterOffersShopsElitesAndEvents()
        {
            var short_ = 0;
            for (var seed = 1; seed <= Seeds; seed++)
            {
                var map = Generate(seed);
                for (var chapter = 1; chapter <= ExpeditionRegionRules.ChapterCount; chapter++)
                {
                    int shops = 0, elites = 0;
                    var first = ExpeditionRegionRules.ChapterStartLayer(chapter);
                    for (var layer = first; layer < first + ExpeditionRegionRules.LayersPerChapter; layer++)
                    {
                        foreach (var option in map.GetLayer(layer).Options)
                        {
                            if (option.NodeType == ExpeditionNodeType.Shop) shops++;
                            if (option.NodeType == ExpeditionNodeType.Elite) elites++;
                        }
                    }

                    if (shops == 0 || elites == 0)
                        short_++;
                }
            }

            Assert.LessOrEqual(short_, Seeds * ExpeditionRegionRules.ChapterCount / 100);
        }

        [Test]
        public void EveryChapterHasWaysideAltarsAndDetourTreasures()
        {
            var lacking = 0;
            for (var seed = 1; seed <= Seeds; seed++)
            {
                var map = Generate(seed);
                for (var chapter = 1; chapter <= ExpeditionRegionRules.ChapterCount; chapter++)
                {
                    int early = 0, late = 0, treasures = 0;
                    var first = ExpeditionRegionRules.ChapterStartLayer(chapter);
                    for (var row = 2; row <= ExpeditionRegionRules.LayersPerChapter - 2; row++)
                    {
                        foreach (var option in map.GetLayer(first + row - 1).Options)
                        {
                            if (option.NodeType == ExpeditionNodeType.Shrine && row < 8) early++;
                            if (option.NodeType == ExpeditionNodeType.Shrine && row > 8) late++;
                            if (option.NodeType == ExpeditionNodeType.Treasure && row != 8) treasures++;
                        }
                    }

                    if (early == 0 || late == 0 || treasures < 1 || treasures > 3)
                        lacking++;
                }
            }

            Assert.LessOrEqual(lacking, Seeds * ExpeditionRegionRules.ChapterCount / 100);
        }

        [Test]
        public void MapKeepsSeveralParallelRoutesOpen()
        {
            int nodes = 0, layers = 0, forks = 0, steps = 0;
            for (var seed = 1; seed <= Seeds; seed++)
            {
                foreach (var layer in Generate(seed).Layers)
                {
                    if (layer.IsBoss)
                        continue;

                    layers++;
                    nodes += layer.Options.Count;
                    foreach (var option in layer.Options)
                    {
                        steps++;
                        if (option.NextIndices.Count > 1)
                            forks++;
                    }
                }
            }

            Assert.GreaterOrEqual(nodes, layers * 3);
            Assert.LessOrEqual(nodes, layers * 4);
            Assert.GreaterOrEqual(forks * 100, steps * 40);
        }

        [Test]
        public void ExtractionIsOfferedOnlyRightAfterARegionBoss()
        {
            var config = new ExpeditionConfig { ChapterLayerCount = ExpeditionRegionRules.FullLayerCount, RunSeed = 5 };
            config.CombatEncounters.Add(new BattleConfig());
            var engine = new ExpeditionEngine(config);
            engine.Run.Map = Generate(5);
            engine.Run.Phase = ExpeditionPhase.RouteSelect;
            engine.Run.Gold = 120;

            for (var completed = 0; completed <= ExpeditionRegionRules.FullLayerCount; completed++)
            {
                engine.Run.Map.NodesCompleted = completed;
                Assert.AreEqual(completed is 15 or 30, engine.CanExtract, $"after layer {completed}");
            }

            engine.Run.Map.NodesCompleted = 15;
            Assert.IsTrue(engine.TryExtract());
            Assert.AreEqual(ExpeditionPhase.RunComplete, engine.Run.Phase);
            Assert.IsTrue(engine.Run.WasExtracted);
            Assert.IsFalse(engine.Run.WasAbandoned);
            Assert.AreEqual(120, engine.Run.Gold);
            Assert.IsFalse(engine.TryExtract());
        }
    }
}
