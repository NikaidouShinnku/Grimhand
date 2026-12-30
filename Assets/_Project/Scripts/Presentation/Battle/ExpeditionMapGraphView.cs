using System;
using System.Collections.Generic;
using System.Text;
using Grimhand.Expedition;
using Grimhand.Expedition.Model;
using Grimhand.Presentation.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    /// <summary>
    /// 一章的分支地图：左侧出发、右侧 Boss。选路时点亮的节点可以直接点；
    /// 地图面板里复用同一张图，只看不点。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ExpeditionMapGraphView : MonoBehaviour
    {
        sealed class NodeVisual
        {
            public RectTransform Rect;
            public Image Icon;
            public int LayerNumber;
            public int OptionIndex;
            public bool Selectable;
            public bool Hovered;
            public float Phase;
        }

        const string IconFolder = "MapIcons/";
        const float NodeSize = 66f;
        const float BossSize = 124f;
        const float SidePad = 66f;
        const float TopPad = 26f;
        const float InfoHeight = 74f;

        static readonly Dictionary<string, Sprite> Icons = new();
        static readonly Color PathIdle = new(0.55f, 0.48f, 0.38f, 0.55f);
        static readonly Color PathWalked = new(0.96f, 0.80f, 0.42f, 1f);
        static readonly Color PathOpen = new(1f, 0.93f, 0.70f, 0.95f);
        static readonly Color PathClosed = new(0.32f, 0.29f, 0.28f, 0.35f);

        RectTransform _root;
        RectTransform _nodesRoot;
        ExpeditionMapPathGraphic _paths;
        Text _info;
        string _defaultInfo = "";
        readonly List<NodeVisual> _nodes = new();
        Action<int> _onSelect;
        ExpeditionEngine _engine;

        public static Sprite LoadIcon(string name)
        {
            if (Icons.TryGetValue(name, out var cached) && cached != null)
                return cached;

            var sprite = Resources.Load<Sprite>(IconFolder + name);
            Icons[name] = sprite;
            return sprite;
        }

        public static Sprite IconFor(ExpeditionNodeType type) => LoadIcon(type switch
        {
            ExpeditionNodeType.Elite => "node_elite",
            ExpeditionNodeType.Event => "node_event",
            ExpeditionNodeType.Shop => "node_shop",
            ExpeditionNodeType.Shrine => "node_shrine",
            ExpeditionNodeType.Treasure => "node_treasure",
            ExpeditionNodeType.Boss => "node_boss",
            _ => "node_combat"
        });

        public static ExpeditionMapGraphView Create(Transform parent, Vector2 size)
        {
            var go = new GameObject("MapGraph", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            var plate = go.GetComponent<Image>();
            plate.sprite = LoadIcon("map_plate");
            plate.type = Image.Type.Sliced;
            plate.pixelsPerUnitMultiplier = 1f;
            plate.color = plate.sprite != null ? Color.white : new Color(0.08f, 0.06f, 0.09f, 0.93f);
            plate.raycastTarget = true;

            var view = go.AddComponent<ExpeditionMapGraphView>();
            view._root = rt;
            view.Build();
            return view;
        }

        void Build()
        {
            var pathGo = new GameObject("Paths", typeof(RectTransform), typeof(CanvasRenderer));
            pathGo.transform.SetParent(_root, false);
            _paths = pathGo.AddComponent<ExpeditionMapPathGraphic>();
            _paths.raycastTarget = false;
            Stretch(_paths.rectTransform);

            var nodesGo = new GameObject("Nodes", typeof(RectTransform));
            nodesGo.transform.SetParent(_root, false);
            _nodesRoot = nodesGo.GetComponent<RectTransform>();
            Stretch(_nodesRoot);

            var infoGo = new GameObject("Info", typeof(RectTransform), typeof(Text));
            infoGo.transform.SetParent(_root, false);
            _info = infoGo.GetComponent<Text>();
            _info.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _info.fontSize = 20;
            _info.alignment = TextAnchor.MiddleCenter;
            _info.color = new Color(0.93f, 0.87f, 0.72f, 1f);
            _info.raycastTarget = false;
            _info.supportRichText = true;
            _info.horizontalOverflow = HorizontalWrapMode.Wrap;
            var infoRt = _info.rectTransform;
            infoRt.anchorMin = Vector2.zero;
            infoRt.anchorMax = new Vector2(1f, 0f);
            infoRt.pivot = new Vector2(0.5f, 0f);
            infoRt.offsetMin = new Vector2(40f, 12f);
            infoRt.offsetMax = new Vector2(-40f, InfoHeight);
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        /// <param name="onSelect">选路回调（PendingRoutes 下标）；为空时只读。</param>
        public void Show(ExpeditionEngine engine, Action<int> onSelect)
        {
            _engine = engine;
            _onSelect = onSelect;
            _nodes.Clear();
            for (var i = _nodesRoot.childCount - 1; i >= 0; i--)
                Destroy(_nodesRoot.GetChild(i).gameObject);

            var run = engine?.Run;
            var map = run?.Map;
            if (map == null || map.Layers.Count == 0)
            {
                _paths.SetPaths(null);
                _info.text = "";
                return;
            }

            var current = Mathf.Clamp(map.NodesCompleted + 1, 1, map.ChapterLayerCount);
            ResolveChapterRange(map, current, out var first, out var last);
            var reachable = CollectReachable(map, current, last, run);
            BuildNodes(map, run, first, last, current, reachable);
            BuildPaths(map, first, last, current, reachable);

            _defaultInfo = onSelect != null
                ? "选择下一步的去处"
                : $"当前位置：第 {Mathf.Max(0, map.NodesCompleted)} 层";
            _info.text = _defaultInfo;
        }

        static void ResolveChapterRange(ExpeditionMapState map, int current, out int first, out int last)
        {
            if (map.ChapterLayerCount != ExpeditionRegionRules.FullLayerCount)
            {
                first = 1;
                last = map.ChapterLayerCount;
                return;
            }

            first = ExpeditionRegionRules.ChapterStartLayer(ExpeditionRegionRules.ChapterOf(current));
            last = first + ExpeditionRegionRules.LayersPerChapter - 1;
        }

        /// <summary>从当前可选节点出发还能走到的节点；走不到的会变暗。</summary>
        HashSet<(int layer, int option)> CollectReachable(
            ExpeditionMapState map, int current, int last, ExpeditionRunState run)
        {
            var result = new HashSet<(int, int)>();
            var layer = map.GetLayer(current);
            if (layer == null)
                return result;

            for (var i = 0; i < layer.Options.Count; i++)
            {
                var isHere = layer.ChosenOptionIndex == i;
                if (isHere || !layer.ChosenOptionIndex.HasValue && _engine.IsReachable(current, i))
                    result.Add((current, i));
            }

            for (var number = current; number < last; number++)
            {
                var row = map.GetLayer(number);
                var next = map.GetLayer(number + 1);
                if (row == null || next == null)
                    break;

                for (var i = 0; i < row.Options.Count; i++)
                {
                    if (!result.Contains((number, i)))
                        continue;

                    var indices = row.Options[i].NextIndices;
                    if (indices.Count == 0)
                    {
                        for (var k = 0; k < next.Options.Count; k++)
                            result.Add((number + 1, k));
                    }
                    else
                    {
                        foreach (var k in indices)
                            result.Add((number + 1, k));
                    }
                }
            }

            return result;
        }

        Vector2 PositionOf(ExpeditionMapLayer layer, int optionIndex, int first, int last)
        {
            var size = _root.sizeDelta;
            var usableWidth = size.x - SidePad * 2f - BossSize * 0.35f;
            var usableHeight = size.y - InfoHeight - TopPad * 2f - NodeSize;
            var steps = Mathf.Max(1, last - first);
            var x = -size.x * 0.5f + SidePad + usableWidth * (layer.LayerNumber - first) / steps;
            var middle = (InfoHeight - TopPad) * 0.5f;
            if (layer.IsBoss || layer.Options.Count == 1 && layer.Options[0].Column == 0)
                return new Vector2(x, middle);

            var option = layer.Options[optionIndex];
            var column = option.Column;
            var t = column / (float)(Grimhand.Expedition.Map.ExpeditionMapGenerator.ColumnCount - 1) - 0.5f;
            // 固定抖动：同一节点每次都在同一位置，但不会排成死板的网格
            var hash = layer.LayerNumber * 73 + optionIndex * 151;
            var jitter = new Vector2(hash % 17 - 8, hash / 3 % 21 - 10);
            return new Vector2(x, middle - t * usableHeight) + jitter;
        }

        void BuildNodes(
            ExpeditionMapState map,
            ExpeditionRunState run,
            int first,
            int last,
            int current,
            HashSet<(int, int)> reachable)
        {
            for (var number = first; number <= last; number++)
            {
                var layer = map.GetLayer(number);
                if (layer == null)
                    continue;

                for (var i = 0; i < layer.Options.Count; i++)
                {
                    var option = layer.Options[i];
                    var routeIndex = _onSelect != null && number == current ? FindRoute(run, i) : -1;
                    var visited = number <= map.NodesCompleted && layer.ChosenOptionIndex == i;
                    var node = CreateNode(option.NodeType, PositionOf(layer, i, first, last));
                    node.LayerNumber = number;
                    node.OptionIndex = i;
                    node.Selectable = routeIndex >= 0;
                    node.Phase = i * 0.9f;
                    node.Icon.color = visited || routeIndex >= 0
                        ? Color.white
                        : reachable.Contains((number, i))
                            ? new Color(0.86f, 0.84f, 0.82f, 1f)
                            : new Color(0.34f, 0.32f, 0.34f, 0.8f);

                    if (visited)
                        AddVisitedMark(node.Rect);
                    WireNode(node, layer, option, routeIndex, number == current || layer.IsRevealed);
                    _nodes.Add(node);
                }
            }
        }

        static int FindRoute(ExpeditionRunState run, int optionIndex)
        {
            for (var i = 0; i < run.PendingRoutes.Count; i++)
            {
                if (run.PendingRoutes[i].MapOptionIndex == optionIndex)
                    return i;
            }

            return -1;
        }

        NodeVisual CreateNode(ExpeditionNodeType type, Vector2 position)
        {
            var size = type == ExpeditionNodeType.Boss ? BossSize : NodeSize;
            var go = new GameObject($"Node_{type}", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_nodesRoot, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = position;
            var image = go.GetComponent<Image>();
            image.sprite = IconFor(type);
            image.preserveAspect = true;
            image.raycastTarget = true;
            return new NodeVisual { Rect = rt, Icon = image };
        }

        static void AddVisitedMark(RectTransform node)
        {
            var go = new GameObject("Done", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(node, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.7f, 0.3f);
            rt.sizeDelta = new Vector2(34f, 31f);
            var image = go.GetComponent<Image>();
            image.sprite = LoadIcon("node_done");
            image.raycastTarget = false;
        }

        void WireNode(
            NodeVisual node, ExpeditionMapLayer layer, ExpeditionMapOption option, int routeIndex, bool showEnemies)
        {
            var trigger = node.Rect.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ =>
            {
                node.Hovered = true;
                _info.text = Describe(layer, option, showEnemies);
                if (node.Selectable)
                    GameAudioService.Instance?.PlayUiButtonHover();
            });
            trigger.triggers.Add(enter);
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ =>
            {
                node.Hovered = false;
                _info.text = _defaultInfo;
            });
            trigger.triggers.Add(exit);

            if (routeIndex < 0)
                return;

            var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
            click.callback.AddListener(_ =>
            {
                GameAudioService.Instance?.PlayUiButtonPress();
                _onSelect?.Invoke(routeIndex);
            });
            trigger.triggers.Add(click);
        }

        string Describe(ExpeditionMapLayer layer, ExpeditionMapOption option, bool showEnemies)
        {
            var text = new StringBuilder();
            text.Append("<b>第 ").Append(layer.LayerNumber).Append(" 层 · ")
                .Append(BattleUiFormatters.DescribeNodeType(option.NodeType)).Append("</b>　")
                .Append(option.Description);

            if (showEnemies && option.NodeType is ExpeditionNodeType.Combat or ExpeditionNodeType.Elite)
            {
                var enemies = DescribeEnemies(option.MonsterEncounterId);
                if (!string.IsNullOrEmpty(enemies))
                    text.Append('\n').Append("敌人：").Append(enemies);
            }

            return text.ToString();
        }

        string DescribeEnemies(string encounterId)
        {
            var encounter = MonsterEncounterCatalog.GetById(encounterId);
            var templates = _engine?.Config?.MonsterTemplates;
            if (encounter == null || templates == null)
                return "";

            var names = new List<string>();
            foreach (var id in encounter.EnemyCharacterIds)
            {
                foreach (var template in templates)
                {
                    if (template.CharacterDefinitionId != id)
                        continue;

                    names.Add(template.DisplayName);
                    break;
                }
            }

            return string.Join("、", names);
        }

        void BuildPaths(
            ExpeditionMapState map, int first, int last, int current, HashSet<(int, int)> reachable)
        {
            var paths = new List<ExpeditionMapPathGraphic.Path>();
            for (var number = first; number < last; number++)
            {
                var row = map.GetLayer(number);
                var next = map.GetLayer(number + 1);
                if (row == null || next == null)
                    continue;

                for (var i = 0; i < row.Options.Count; i++)
                {
                    var indices = row.Options[i].NextIndices;
                    for (var k = 0; k < next.Options.Count; k++)
                    {
                        if (indices.Count > 0 && !indices.Contains(k))
                            continue;

                        var fromChosen = row.ChosenOptionIndex == i;
                        var walked = fromChosen && next.ChosenOptionIndex == k && number + 1 <= map.NodesCompleted;
                        var open = fromChosen && number + 1 == current;
                        var alive = reachable.Contains((number, i)) && reachable.Contains((number + 1, k));
                        paths.Add(new ExpeditionMapPathGraphic.Path
                        {
                            From = PositionOf(row, i, first, last),
                            To = PositionOf(next, k, first, last),
                            Color = walked ? PathWalked : open ? PathOpen : alive ? PathIdle : PathClosed,
                            Size = walked || open ? 6f : 4.5f
                        });
                    }
                }
            }

            _paths.SetPaths(paths);
        }

        void Update()
        {
            foreach (var node in _nodes)
            {
                if (node.Rect == null)
                    continue;

                var target = node.Hovered ? 1.22f : 1f;
                if (node.Selectable && !node.Hovered)
                    target = 1.1f + 0.07f * Mathf.Sin(Time.unscaledTime * 3.6f + node.Phase);
                var scale = Mathf.Lerp(node.Rect.localScale.x, target, 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime));
                node.Rect.localScale = new Vector3(scale, scale, 1f);
            }
        }
    }
}
