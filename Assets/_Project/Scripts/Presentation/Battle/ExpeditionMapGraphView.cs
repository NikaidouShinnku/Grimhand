using System;
using System.Collections.Generic;
using Grimhand.Expedition;
using Grimhand.Expedition.Model;
using Grimhand.Presentation.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    /// <summary>
    /// 远征分支地图：整趟远征是一张横向长图，左侧出发，一路深入。
    /// 选路界面里点亮的节点可以直接点；其他界面打开的是同一张图，只看不点。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ExpeditionMapGraphView : MonoBehaviour
    {
        sealed class NodeVisual
        {
            public RectTransform Rect;
            public Image Icon;
            public Image Glow;
            public bool Selectable;
            public bool Hovered;
            public float Phase;
        }

        sealed class NodeInput : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
        {
            public Action<bool> Hover;
            public Action Click;

            public void OnPointerEnter(PointerEventData eventData) => Hover?.Invoke(true);
            public void OnPointerExit(PointerEventData eventData) => Hover?.Invoke(false);

            public void OnPointerClick(PointerEventData eventData)
            {
                if (!eventData.dragging)
                    Click?.Invoke();
            }
        }

        public static readonly Vector2 Size = new(1640f, 660f);
        /// <summary>地图底边离屏幕底边的距离；选路界面与随时查看用同一位置。</summary>
        public const float BottomOffset = 72f;

        const string IconFolder = "MapIcons/";
        const float NodeSize = 76f;
        const float BossSize = 142f;
        const float LayerSpacing = 118f;
        const float SidePad = 96f;
        const float TopPad = 48f;
        const float FramePad = 16f;
        const float FocusPoint = 0.24f;

        static readonly Dictionary<string, Sprite> Icons = new();
        static readonly Color PathIdle = new(0.62f, 0.55f, 0.45f, 0.55f);
        static readonly Color PathWalked = new(0.90f, 0.72f, 0.36f, 0.95f);
        static readonly Color PathOpen = new(1f, 0.92f, 0.62f, 1f);
        static readonly Color PathClosed = new(0.32f, 0.29f, 0.28f, 0.30f);
        static readonly Color NodeReachable = new(0.60f, 0.58f, 0.60f, 1f);
        static readonly Color NodeClosed = new(0.27f, 0.25f, 0.28f, 0.85f);

        RectTransform _root;
        RectTransform _viewport;
        RectTransform _content;
        RectTransform _regionsRoot;
        RectTransform _nodesRoot;
        ScrollRect _scroll;
        ExpeditionMapPathGraphic _paths;
        ExpeditionMapPathGraphic _openPaths;
        RectTransform _bubble;
        Text _bubbleText;
        readonly List<NodeVisual> _nodes = new();
        Action<int> _onSelect;
        ExpeditionEngine _engine;
        int _focusedLayer = -1;
        ExpeditionMapState _focusedMap;
        float _scrollTarget;
        bool _scrolling;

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

        public static ExpeditionMapGraphView Create(Transform parent)
        {
            var plate = UiSkin.Create("MapGraph", parent, "map_plate", raycast: true);
            UiSkin.Slice(plate, "map_plate", 1f);
            plate.color = Color.white;
            var rt = plate.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = Size;
            rt.anchoredPosition = new Vector2(0f, BottomOffset);

            var view = plate.gameObject.AddComponent<ExpeditionMapGraphView>();
            view._root = rt;
            view.Build();
            return view;
        }

        void Build()
        {
            _viewport = CreateLayer("Viewport", _root);
            _viewport.offsetMin = new Vector2(FramePad, FramePad);
            _viewport.offsetMax = new Vector2(-FramePad, -FramePad);
            _viewport.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(46, 0);
            var catcher = _viewport.gameObject.AddComponent<Image>();
            catcher.color = Color.clear;

            _content = CreateLayer("Content", _viewport);
            _content.anchorMin = new Vector2(0f, 0f);
            _content.anchorMax = new Vector2(0f, 1f);
            _content.pivot = new Vector2(0f, 0.5f);

            _scroll = _viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = _viewport;
            _scroll.content = _content;
            _scroll.horizontal = true;
            _scroll.vertical = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 60f;

            _regionsRoot = CreateLayer("Regions", _content);
            _paths = CreatePaths("Paths");
            _openPaths = CreatePaths("OpenPaths");
            _openPaths.Flowing = true;
            _nodesRoot = CreateLayer("Nodes", _content);

            var bubble = UiSkin.Create("NodeName", _content, "chip");
            UiSkin.Slice(bubble, "chip", 2f);
            _bubble = bubble.rectTransform;
            _bubble.anchorMin = _bubble.anchorMax = new Vector2(0f, 0.5f);
            _bubble.pivot = new Vector2(0.5f, 0f);
            _bubble.sizeDelta = new Vector2(150f, 40f);
            var edge = UiSkin.Create("Edge", _bubble, "chip_edge");
            UiSkin.Slice(edge, "chip_edge", 2f);
            edge.color = new Color(0.80f, 0.62f, 0.32f, 1f);
            Stretch(edge.rectTransform);
            _bubbleText = CreateText("Name", _bubble, 19, UiSkin.Gold);
            Stretch(_bubbleText.rectTransform);
            _bubble.gameObject.SetActive(false);
        }

        static RectTransform CreateLayer(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            Stretch(rt);
            return rt;
        }

        ExpeditionMapPathGraphic CreatePaths(string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(_content, false);
            var graphic = go.AddComponent<ExpeditionMapPathGraphic>();
            graphic.raycastTarget = false;
            var rt = graphic.rectTransform;
            Stretch(rt);
            rt.pivot = new Vector2(0f, 0.5f);
            return graphic;
        }

        static Text CreateText(string name, Transform parent, int size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.font = UiFonts.Body;
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.raycastTarget = false;
            return text;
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
            Clear(_nodesRoot);
            Clear(_regionsRoot);
            _bubble.gameObject.SetActive(false);

            var run = engine?.Run;
            var map = run?.Map;
            if (map == null || map.Layers.Count == 0)
            {
                _paths.SetPaths(null);
                _openPaths.SetPaths(null);
                return;
            }

            var last = map.ChapterLayerCount;
            var current = Mathf.Clamp(map.NodesCompleted + 1, 1, last);
            var viewWidth = _root.sizeDelta.x - FramePad * 2f;
            _spacing = Mathf.Max(LayerSpacing, (viewWidth - SidePad * 2f) / Mathf.Max(1, last - 1));
            var width = SidePad * 2f + _spacing * (last - 1);
            _content.sizeDelta = new Vector2(width, 0f);

            var reachable = CollectReachable(map, current, last, run);
            BuildRegions(map, last, width);
            BuildNodes(map, run, last, current, reachable);
            BuildPaths(map, last, current, reachable);
            Focus(map, current, width, viewWidth);
        }

        float _spacing = LayerSpacing;

        static void Clear(Transform root)
        {
            for (var i = root.childCount - 1; i >= 0; i--)
                Destroy(root.GetChild(i).gameObject);
        }

        /// <summary>同一张图从上次停留处滑到当前层；换了一趟远征则直接定位。</summary>
        void Focus(ExpeditionMapState map, int current, float width, float viewWidth)
        {
            _scrollTarget = -Mathf.Clamp(XOf(current) - viewWidth * FocusPoint, 0f, Mathf.Max(0f, width - viewWidth));
            if (_focusedMap != map)
            {
                _content.anchoredPosition = new Vector2(_scrollTarget, 0f);
                _scrolling = false;
            }
            else if (_focusedLayer != current || _onSelect == null)
            {
                _scrolling = true;
            }

            _focusedMap = map;
            _focusedLayer = current;
            _scroll.velocity = Vector2.zero;
        }

        /// <summary>洞窟、地牢、海渊只用底色和地名区分，路是连着的。</summary>
        void BuildRegions(ExpeditionMapState map, int last, float width)
        {
            if (last != ExpeditionRegionRules.FullLayerCount)
                return;

            for (var region = 1; region <= ExpeditionRegionRules.ChapterCount; region++)
            {
                var first = ExpeditionRegionRules.ChapterStartLayer(region);
                var end = first + ExpeditionRegionRules.LayersPerChapter - 1;
                var from = region == 1 ? 0f : XOf(first) - _spacing * 0.5f;
                var to = end >= last ? width : XOf(end) + _spacing * 0.5f;
                var go = new GameObject($"Region_{region}", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(_regionsRoot, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(from, 0f);
                rt.sizeDelta = new Vector2(to - from, 0f);
                var image = go.GetComponent<Image>();
                image.raycastTarget = false;
                image.color = region switch
                {
                    1 => new Color(0.020f, 0.040f, 0.075f, 0.62f),
                    2 => new Color(0.075f, 0.030f, 0.018f, 0.62f),
                    _ => new Color(0.010f, 0.060f, 0.060f, 0.62f)
                };
            }
        }

        float XOf(int layerNumber) => SidePad + _spacing * (layerNumber - 1);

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

        Vector2 PositionOf(ExpeditionMapLayer layer, int optionIndex)
        {
            var x = XOf(layer.LayerNumber);
            if (layer.IsBoss || layer.Options.Count == 1 && layer.Options[0].Column == 0)
                return new Vector2(x, 0f);

            var usableHeight = _root.sizeDelta.y - FramePad * 2f - TopPad * 2f - NodeSize;
            var column = layer.Options[optionIndex].Column;
            var t = column / (float)(Grimhand.Expedition.Map.ExpeditionMapGenerator.ColumnCount - 1) - 0.5f;
            // 固定抖动：同一节点每次都在同一位置，但不会排成死板的网格
            var hash = layer.LayerNumber * 73 + optionIndex * 151;
            var jitter = new Vector2(hash % 23 - 11, hash / 3 % 27 - 13);
            return new Vector2(x, -t * usableHeight) + jitter;
        }

        void BuildNodes(
            ExpeditionMapState map, ExpeditionRunState run, int last, int current, HashSet<(int, int)> reachable)
        {
            for (var number = 1; number <= last; number++)
            {
                var layer = map.GetLayer(number);
                if (layer == null)
                    continue;

                for (var i = 0; i < layer.Options.Count; i++)
                {
                    var option = layer.Options[i];
                    var routeIndex = _onSelect != null && number == current ? FindRoute(run, i) : -1;
                    var visited = number <= map.NodesCompleted && layer.ChosenOptionIndex == i;
                    var here = _onSelect == null && number == current && reachable.Contains((number, i));
                    var hidden = IsFogged(run, layer, current);
                    var node = CreateNode(option.NodeType, PositionOf(layer, i), routeIndex >= 0 || here);
                    if (hidden)
                        node.Icon.sprite = LoadIcon("node_fog");
                    node.Selectable = routeIndex >= 0;
                    node.Phase = i * 0.9f;
                    node.Icon.color = visited || routeIndex >= 0 || here
                        ? Color.white
                        : reachable.Contains((number, i)) ? NodeReachable : NodeClosed;

                    if (visited)
                        AddVisitedMark(node.Icon.rectTransform);
                    WireNode(node, hidden ? "迷雾" : BattleUiFormatters.DescribeNodeType(option.NodeType), routeIndex);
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

        NodeVisual CreateNode(ExpeditionNodeType type, Vector2 position, bool highlighted)
        {
            var size = type == ExpeditionNodeType.Boss ? BossSize : NodeSize;
            var go = new GameObject($"Node_{type}", typeof(RectTransform));
            go.transform.SetParent(_nodesRoot, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = position;

            var node = new NodeVisual { Rect = rt };
            if (highlighted)
            {
                node.Glow = AddCentered(rt, "Glow", "node_glow", size * 2.1f);
                AddCentered(rt, "Ring", "node_ring", size * 1.24f);
            }

            node.Icon = AddCentered(rt, "Icon", "node_ring", size);
            node.Icon.sprite = IconFor(type);
            node.Icon.preserveAspect = true;
            node.Icon.raycastTarget = true;
            return node;
        }

        static Image AddCentered(Transform parent, string name, string sprite, float size)
        {
            var image = UiSkin.Create(name, parent, sprite);
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            return image;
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

        /// <summary>深渊契约「浓雾」：只看得清接下来两层是什么，首领除外。</summary>
        static bool IsFogged(ExpeditionRunState run, ExpeditionMapLayer layer, int current) =>
            DifficultyRules.Has(run.Difficulty, DifficultyRules.MapFog)
            && !layer.IsBoss
            && layer.LayerNumber >= current + DifficultyRules.FogVisibleLayers;

        void WireNode(NodeVisual node, string label, int routeIndex)
        {
            var input = node.Icon.gameObject.AddComponent<NodeInput>();
            input.Hover = entered =>
            {
                node.Hovered = entered;
                ShowName(entered ? node : null, label);
                if (entered && node.Selectable)
                    GameAudioService.Instance?.PlayUiButtonHover();
            };
            if (routeIndex < 0)
                return;

            input.Click = () =>
            {
                GameAudioService.Instance?.PlayUiButtonPress();
                _onSelect?.Invoke(routeIndex);
            };
        }

        /// <summary>只写关卡类型，不预告里面有什么。</summary>
        void ShowName(NodeVisual node, string label)
        {
            _bubble.gameObject.SetActive(node != null);
            if (node == null)
                return;

            _bubbleText.text = label;
            var above = node.Rect.sizeDelta.y * 0.62f + 8f;
            var ceiling = (_root.sizeDelta.y - FramePad * 2f) * 0.5f - _bubble.sizeDelta.y - 4f;
            var y = node.Rect.anchoredPosition.y + above;
            if (y > ceiling)
                y = node.Rect.anchoredPosition.y - node.Rect.sizeDelta.y * 0.66f - _bubble.sizeDelta.y;
            _bubble.anchoredPosition = new Vector2(node.Rect.anchoredPosition.x, y);
            _bubble.SetAsLastSibling();
        }

        void BuildPaths(ExpeditionMapState map, int last, int current, HashSet<(int, int)> reachable)
        {
            var paths = new List<ExpeditionMapPathGraphic.Path>();
            var openPaths = new List<ExpeditionMapPathGraphic.Path>();
            for (var number = 1; number < last; number++)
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

                        var fromChosen = row.ChosenOptionIndex == i && number <= map.NodesCompleted;
                        var walked = fromChosen && next.ChosenOptionIndex == k && number + 1 <= map.NodesCompleted;
                        var open = fromChosen && number + 1 == current && reachable.Contains((number + 1, k));
                        var alive = reachable.Contains((number, i)) && reachable.Contains((number + 1, k));
                        (open ? openPaths : paths).Add(new ExpeditionMapPathGraphic.Path
                        {
                            From = PositionOf(row, i),
                            To = PositionOf(next, k),
                            Color = walked ? PathWalked : open ? PathOpen : alive ? PathIdle : PathClosed,
                            Size = open ? 8f : walked ? 6.5f : 5f
                        });
                    }
                }
            }

            _paths.SetPaths(paths);
            _openPaths.SetPaths(openPaths);
        }

        void Update()
        {
            if (_scrolling)
            {
                var x = Mathf.Lerp(_content.anchoredPosition.x, _scrollTarget, 1f - Mathf.Exp(-7f * Time.unscaledDeltaTime));
                _content.anchoredPosition = new Vector2(x, 0f);
                _scrolling = Mathf.Abs(x - _scrollTarget) > 1f && _scroll.velocity.sqrMagnitude < 1f;
            }

            var wave = Time.unscaledTime * 3.4f;
            foreach (var node in _nodes)
            {
                if (node.Rect == null)
                    continue;

                var pulse = 0.5f + 0.5f * Mathf.Sin(wave + node.Phase);
                if (node.Glow != null)
                {
                    node.Glow.color = new Color(1f, 1f, 1f, 0.35f + 0.55f * pulse);
                }

                var target = node.Hovered ? 1.18f : node.Selectable ? 1.06f + 0.05f * pulse : 1f;
                var scale = Mathf.Lerp(node.Rect.localScale.x, target, 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime));
                node.Rect.localScale = new Vector3(scale, scale, 1f);
            }
        }
    }
}
