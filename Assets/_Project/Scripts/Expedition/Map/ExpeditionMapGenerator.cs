using System.Collections.Generic;
using Grimhand.Core;
using Grimhand.Expedition;
using Grimhand.Expedition.Events;
using Grimhand.Expedition.Model;

namespace Grimhand.Expedition.Map
{
    /// <summary>
    /// 分支地图：每章从底部若干起点出发，沿连线一路走到 Boss。
    /// 规则：非战斗节点后面必须接战斗，所以任何路线都躲不开战斗；
    /// 每章中段固定一层宝箱，Boss 前固定一层祭坛（营火）；
    /// 途中前后两半各有祭坛，另有一两处岔路宝箱。
    /// </summary>
    public static class ExpeditionMapGenerator
    {
        public const int ColumnCount = 5;
        const int PathWalkersPerChapter = 5;
        const int TreasureLayerInChapter = 8;
        const int EliteFirstLayerInChapter = 5;
        const int MaxTypeAttempts = 240;
        const int ExtraBranchChancePercent = 75;
        const int FourLaneChancePercent = 55;
        const int MaxStepAttempts = 24;
        const int MaxDetourTreasures = 3;

        public static ExpeditionMapState Generate(ExpeditionConfig config, ExpeditionRunState run, BattleRng rng)
        {
            var layerCount = config.ChapterLayerCount > 0
                ? config.ChapterLayerCount
                : ExpeditionMapState.DefaultChapterLayerCount;

            var map = new ExpeditionMapState { ChapterLayerCount = layerCount };
            var first = 1;
            while (first <= layerCount)
            {
                var boss = first;
                while (boss < layerCount && !ExpeditionRegionRules.IsMandatoryBossLayer(boss))
                    boss++;

                BuildChapter(map, first, boss, config, run, rng);
                first = boss + 1;
            }

            return map;
        }

        static void BuildChapter(
            ExpeditionMapState map,
            int first,
            int boss,
            ExpeditionConfig config,
            ExpeditionRunState run,
            BattleRng rng)
        {
            var rows = BuildTopology(boss - first, first > 1, rng);
            var types = new ExpeditionNodeType[rows.Count][];
            var candidate = new ExpeditionNodeType[rows.Count][];
            var best = int.MaxValue;
            for (var attempt = 0; attempt < MaxTypeAttempts && best > 0; attempt++)
            {
                AssignTypes(rows, candidate, first > 1, rng);
                var missing = CountMissing(rows, candidate);
                if (missing >= best)
                    continue;

                best = missing;
                System.Array.Copy(candidate, types, types.Length);
            }

            for (var r = 0; r < rows.Count; r++)
            {
                var layerNumber = first + r;
                var layer = new ExpeditionMapLayer { LayerNumber = layerNumber };
                for (var i = 0; i < rows[r].Count; i++)
                {
                    var option = CreateOption(types[r][i], layerNumber, i, config, run, rng);
                    option.Column = rows[r][i].Column;
                    option.NextIndices.AddRange(rows[r][i].Next);
                    layer.Options.Add(option);
                }

                map.Layers.Add(layer);
            }

            var bossLayer = new ExpeditionMapLayer { LayerNumber = boss, IsBoss = true };
            bossLayer.Options.Add(CreateBossOption(boss));
            map.Layers.Add(bossLayer);
        }

        sealed class MapNode
        {
            public int Column;
            public readonly List<int> Next = new();
        }

        /// <summary>从起点放出几名“行路人”，每层左右最多移动一列且不交叉，走过的格子就是节点。</summary>
        static List<List<MapNode>> BuildTopology(int rowCount, bool singleEntrance, BattleRng rng)
        {
            var walkers = new int[PathWalkersPerChapter];
            var columns = new List<int>();
            for (var c = 0; c < ColumnCount; c++)
                columns.Add(c);
            for (var w = 0; w < walkers.Length; w++)
            {
                var pick = rng.NextIndex(columns.Count);
                walkers[w] = columns[pick];
                columns.RemoveAt(pick);
            }

            System.Array.Sort(walkers);
            var rows = new List<List<MapNode>>();
            for (var r = 0; r < rowCount; r++)
            {
                var row = new List<MapNode>();
                if (r == 0 && singleEntrance)
                {
                    row.Add(new MapNode { Column = ColumnCount / 2 });
                    rows.Add(row);
                    continue;
                }

                var previousWalkers = (int[])walkers.Clone();
                if (r > 0 && !(r == 1 && singleEntrance))
                {
                    StepWalkers(walkers, previousWalkers, rng);
                }

                foreach (var column in walkers)
                {
                    if (IndexOfColumn(row, column) < 0)
                        row.Add(new MapNode { Column = column });
                }

                if (r > 0)
                {
                    var previous = rows[r - 1];
                    for (var w = 0; w < walkers.Length; w++)
                    {
                        var from = r == 1 && singleEntrance
                            ? 0
                            : IndexOfColumn(previous, previousWalkers[w]);
                        var to = IndexOfColumn(row, walkers[w]);
                        if (from >= 0 && to >= 0 && !previous[from].Next.Contains(to))
                            previous[from].Next.Add(to);
                    }
                }

                rows.Add(row);
            }

            for (var r = 0; r + 1 < rows.Count; r++)
                AddExtraBranches(rows[r], rows[r + 1], rng);

            // Boss 前一层全部汇入 Boss。
            if (rows.Count > 0)
            {
                foreach (var node in rows[rows.Count - 1])
                    node.Next.Add(0);
            }

            return rows;
        }

        /// <summary>每人左右最多挪一列且不交叉；多试几次，尽量保持三四条路并行，不让大家挤到一起。</summary>
        static void StepWalkers(int[] walkers, int[] from, BattleRng rng)
        {
            var wanted = rng.NextIndex(100) < FourLaneChancePercent ? 4 : 3;
            var trial = new int[walkers.Length];
            var bestLanes = 0;
            for (var attempt = 0; attempt < MaxStepAttempts && bestLanes != wanted; attempt++)
            {
                var lanes = 0;
                for (var w = 0; w < trial.Length; w++)
                {
                    var min = w > 0 ? trial[w - 1] : 0;
                    trial[w] = System.Math.Max(min, System.Math.Min(ColumnCount - 1, from[w] + rng.NextInt(-1, 2)));
                    if (w == 0 || trial[w] != trial[w - 1])
                        lanes++;
                }

                if (System.Math.Abs(lanes - wanted) >= System.Math.Abs(bestLanes - wanted))
                    continue;

                bestLanes = lanes;
                System.Array.Copy(trial, walkers, trial.Length);
            }
        }

        /// <summary>给只有一条出路的节点补岔路：只连相邻列，且不与已有连线交叉。</summary>
        static void AddExtraBranches(List<MapNode> row, List<MapNode> nextRow, BattleRng rng)
        {
            for (var i = 0; i < row.Count; i++)
            {
                for (var to = 0; to < nextRow.Count; to++)
                {
                    if (row[i].Next.Count >= 3 || row[i].Next.Contains(to)
                        || System.Math.Abs(nextRow[to].Column - row[i].Column) > 1
                        || rng.NextIndex(100) >= ExtraBranchChancePercent)
                        continue;

                    var crosses = false;
                    for (var j = 0; j < row.Count && !crosses; j++)
                    {
                        foreach (var other in row[j].Next)
                            crosses |= j < i && other > to || j > i && other < to;
                    }

                    if (!crosses)
                        row[i].Next.Add(to);
                }

                row[i].Next.Sort();
            }
        }

        static int IndexOfColumn(List<MapNode> row, int column)
        {
            for (var i = 0; i < row.Count; i++)
            {
                if (row[i].Column == column)
                    return i;
            }

            return -1;
        }

        static void AssignTypes(
            List<List<MapNode>> rows,
            ExpeditionNodeType[][] types,
            bool startsWithCamp,
            BattleRng rng)
        {
            var rowCount = rows.Count;
            for (var r = 0; r < rowCount; r++)
            {
                types[r] = new ExpeditionNodeType[rows[r].Count];
                for (var i = 0; i < rows[r].Count; i++)
                    types[r][i] = PickType(rows, types, r, i, rowCount, startsWithCamp, rng);
            }
        }

        static ExpeditionNodeType PickType(
            List<List<MapNode>> rows,
            ExpeditionNodeType[][] types,
            int r,
            int index,
            int rowCount,
            bool startsWithCamp,
            BattleRng rng)
        {
            var layer = r + 1;
            if (r == 0)
                return startsWithCamp ? ExpeditionNodeType.Shrine : ExpeditionNodeType.Combat;
            if (r == rowCount - 1 && rowCount >= 4)
                return ExpeditionNodeType.Shrine;
            if (layer == TreasureLayerInChapter && rowCount >= TreasureLayerInChapter + 2)
                return ExpeditionNodeType.Treasure;

            var parentPeaceful = false;
            var parentElite = false;
            var siblings = new HashSet<ExpeditionNodeType>();
            for (var p = 0; p < rows[r - 1].Count; p++)
            {
                if (!rows[r - 1][p].Next.Contains(index))
                    continue;

                parentPeaceful |= !IsFight(types[r - 1][p]);
                parentElite |= types[r - 1][p] == ExpeditionNodeType.Elite;
                foreach (var sibling in rows[r - 1][p].Next)
                {
                    if (sibling < index)
                        siblings.Add(types[r][sibling]);
                }
            }

            var nextIsPeaceful = r + 1 == rowCount - 1 && rowCount >= 4
                                 || layer + 1 == TreasureLayerInChapter && rowCount >= TreasureLayerInChapter + 2;
            var eliteAllowed = layer >= EliteFirstLayerInChapter && !parentElite;
            var pool = new List<(ExpeditionNodeType type, int weight)>
            {
                (ExpeditionNodeType.Combat, 34)
            };
            if (eliteAllowed)
                pool.Add((ExpeditionNodeType.Elite, 18));

            if (!parentPeaceful && !nextIsPeaceful)
            {
                pool.Add((ExpeditionNodeType.Event, 30));
                pool.Add((ExpeditionNodeType.Shop, layer >= 3 ? 14 : 0));
                pool.Add((ExpeditionNodeType.Shrine, layer >= 4 ? 20 : 0));
                pool.Add((ExpeditionNodeType.Treasure, layer >= 3 ? 9 : 0));
            }

            // 同一岔路口尽量给出不同类型，选择才有意义。
            var total = 0;
            for (var i = 0; i < pool.Count; i++)
            {
                if (siblings.Contains(pool[i].type))
                    pool[i] = (pool[i].type, pool[i].weight / 6);
                total += pool[i].weight;
            }

            var roll = rng.NextInt(0, System.Math.Max(1, total));
            foreach (var entry in pool)
            {
                roll -= entry.weight;
                if (roll < 0)
                    return entry.type;
            }

            return ExpeditionNodeType.Combat;
        }

        static bool IsFight(ExpeditionNodeType type) =>
            type is ExpeditionNodeType.Combat or ExpeditionNodeType.Elite or ExpeditionNodeType.Boss;

        /// <summary>
        /// 每章至少 2 商店、2 精英、3 事件；宝箱层前后各有祭坛，且任何入口都能走到一座；
        /// 岔路宝箱 1–3 处。返回还缺几项，0 为合格（短图不要求）。
        /// </summary>
        static int CountMissing(List<List<MapNode>> rows, ExpeditionNodeType[][] types)
        {
            if (types.Length < 12)
                return 0;

            const int treasureRow = TreasureLayerInChapter - 1;
            int shops = 0, elites = 0, events = 0, earlyShrines = 0, lateShrines = 0, treasures = 0;
            for (var r = 1; r < types.Length - 1; r++)
            {
                foreach (var type in types[r])
                {
                    switch (type)
                    {
                        case ExpeditionNodeType.Shop: shops++; break;
                        case ExpeditionNodeType.Elite: elites++; break;
                        case ExpeditionNodeType.Event: events++; break;
                        case ExpeditionNodeType.Shrine when r < treasureRow: earlyShrines++; break;
                        case ExpeditionNodeType.Shrine: lateShrines++; break;
                        case ExpeditionNodeType.Treasure when r != treasureRow: treasures++; break;
                    }
                }
            }

            return System.Math.Max(0, 2 - shops)
                   + System.Math.Max(0, 2 - elites)
                   + System.Math.Max(0, 3 - events)
                   + System.Math.Max(0, 1 - earlyShrines)
                   + System.Math.Max(0, 1 - lateShrines)
                   + System.Math.Max(0, 1 - treasures)
                   + System.Math.Max(0, treasures - MaxDetourTreasures)
                   + CountEntrancesWithoutShrine(rows, types);
        }

        /// <summary>有几个入口无论怎么走都碰不到途中祭坛（不算首层和 Boss 前一层）。</summary>
        static int CountEntrancesWithoutShrine(List<List<MapNode>> rows, ExpeditionNodeType[][] types)
        {
            var next = new bool[rows[rows.Count - 1].Count];
            for (var r = rows.Count - 2; r >= 0; r--)
            {
                var current = new bool[rows[r].Count];
                for (var i = 0; i < current.Length; i++)
                {
                    current[i] = r > 0 && types[r][i] == ExpeditionNodeType.Shrine;
                    foreach (var to in rows[r][i].Next)
                        current[i] |= next[to];
                }

                next = current;
            }

            var missing = 0;
            foreach (var reaches in next)
            {
                if (!reaches)
                    missing++;
            }

            return missing;
        }

        public static void ForceBossLayer(ExpeditionMapState map, int layerNumber)
        {
            var layer = map?.GetLayer(layerNumber);
            if (layer == null)
                return;

            layer.IsBoss = true;
            layer.Options.Clear();
            layer.Options.Add(CreateBossOption(layerNumber));
        }

        /// <summary>把中途某层改成唯一的首领房，并接好前后连线。</summary>
        public static void ForceBossGate(ExpeditionMapState map, int layerNumber)
        {
            var layer = map?.GetLayer(layerNumber);
            if (layer == null)
                return;

            ForceBossLayer(map, layerNumber);
            var next = map.GetLayer(layerNumber + 1);
            for (var i = 0; next != null && i < next.Options.Count; i++)
                layer.Options[0].NextIndices.Add(i);

            var previous = map.GetLayer(layerNumber - 1);
            if (previous == null)
                return;

            foreach (var option in previous.Options)
            {
                option.NextIndices.Clear();
                option.NextIndices.Add(0);
            }
        }

        static ExpeditionMapOption CreateOption(
            ExpeditionNodeType type,
            int layer,
            int index,
            ExpeditionConfig config,
            ExpeditionRunState run,
            BattleRng rng)
        {
            var option = new ExpeditionMapOption
            {
                NodeType = type,
                PathSpriteIndex = ExpeditionRewardRoller.RollPathSpriteIndex(rng),
                EncounterIndex = config.CombatEncounters.Count > 0
                    ? rng.NextIndex(config.CombatEncounters.Count)
                    : 0,
                IsElite = type == ExpeditionNodeType.Elite
            };

            if (type is ExpeditionNodeType.Combat or ExpeditionNodeType.Elite)
                AssignMonsterEncounter(option, layer, rng);

            FillOptionMeta(option, layer, index, config, run, rng);
            return option;
        }

        static void AssignMonsterEncounter(ExpeditionMapOption option, int layer, BattleRng rng)
        {
            if (option == null || rng == null)
                return;

            option.IsElite = option.NodeType == ExpeditionNodeType.Elite;
            option.MonsterEncounterId = MonsterEncounterCatalog.Roll(layer, option.IsElite, rng);
        }

        static void FillOptionMeta(
            ExpeditionMapOption option,
            int layer,
            int index,
            ExpeditionConfig config,
            ExpeditionRunState run,
            BattleRng rng)
        {
            switch (option.NodeType)
            {
                case ExpeditionNodeType.Boss:
                    option.DisplayName = "守关 Boss";
                    option.Description = ExpeditionRegionRules.IsMandatoryBossLayer(layer)
                        ? $"第 {layer} 层守关 Boss：唯一通路。"
                        : $"第 {layer} 层终局守关。";
                    break;
                case ExpeditionNodeType.Combat:
                    option.DisplayName = Pick(ExpeditionNodeNames.Combat, layer, index);
                    option.Description = "普通战斗：获得经验与金币。";
                    break;
                case ExpeditionNodeType.Elite:
                    option.DisplayName = Pick(ExpeditionNodeNames.Elite, layer, index);
                    option.Description = "精英战斗：更高难度，遗物奖励。";
                    option.IsElite = true;
                    break;
                case ExpeditionNodeType.Treasure:
                    option.TreasureTier = RollTreasureTier(rng);
                    option.DisplayName = option.TreasureTier switch
                    {
                        ExpeditionTreasureTiers.Fancy => "华丽宝箱",
                        ExpeditionTreasureTiers.Cursed => "诅咒宝箱",
                        _ => "普通木箱"
                    };
                    option.Description = "开箱获得卡牌、金币或消耗品。";
                    break;
                case ExpeditionNodeType.Event:
                    // 事件在踏入节点时按当时的金币、遗物、队伍条件抽取，不在生成地图时写死。
                    option.EventId = "";
                    option.DisplayName = Pick(ExpeditionNodeNames.MysteryPath, layer, index);
                    option.Description = ExpeditionRouteCopy.MysteryPathDescription;
                    break;
                case ExpeditionNodeType.Shop:
                    option.DisplayName = Pick(ExpeditionNodeNames.Shop, layer, index);
                    option.Description = "购买卡包、遗物与消耗品，也可以花钱删牌。";
                    break;
                case ExpeditionNodeType.Shrine:
                    option.ShrineId = "";
                    option.DisplayName = "祭坛";
                    option.Description = "生火休整回复生命，刻印或强化卡牌。";
                    break;
            }
        }

        static ExpeditionMapOption CreateBossOption(int layer) =>
            new()
            {
                NodeType = ExpeditionNodeType.Boss,
                DisplayName = "守关 Boss",
                Description = ExpeditionRegionRules.IsMandatoryBossLayer(layer)
                    ? $"第 {layer} 层守关 Boss：唯一通路。"
                    : $"第 {layer} 层终局守关。",
                PathSpriteIndex = 0,
                EncounterIndex = 0
            };

        static string RollTreasureTier(BattleRng rng)
        {
            var roll = rng.NextIndex(100);
            if (roll < 50) return ExpeditionTreasureTiers.Common;
            if (roll < 85) return ExpeditionTreasureTiers.Fancy;
            return ExpeditionTreasureTiers.Cursed;
        }

        static string Pick(string[] pool, int layer, int index) =>
            pool[(layer + index) % pool.Length];
    }

    static class ExpeditionNodeNames
    {
        public static readonly string[] Combat =
        {
            "哥布林哨站", "暗影通道", "断裂石桥", "低语深坑", "蛮兵营地", "腐化洞窟"
        };

        public static readonly string[] Elite =
        {
            "精英战阵", "骸骨要塞", "幽魂祭坛", "堕落骑士厅"
        };

        public static readonly string[] Shop =
        {
            "流浪商人", "黑市帐篷", "旅途驿站"
        };

        /// <summary>选路时不揭示节点类型（事件等）用的洞窟名。</summary>
        public static readonly string[] MysteryPath =
        {
            "暗影通道", "断裂石桥", "低语深坑", "腐化洞窟", "迷雾岔路", "坍塌矿道"
        };
    }
}
