using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    /// <summary>
    /// 悬停任意卡牌时，在牌的旁边逐条列出关键词解释。由 CardView 直接驱动，
    /// 因此手牌、奖励、商店、军营、图鉴等所有出现卡牌的地方都有。
    /// </summary>
    [DefaultExecutionOrder(32002)]
    public sealed class CardKeywordPanel : MonoBehaviour
    {
        const float Width = 300f;
        const float Gap = 12f;
        const float ScreenPad = 10f;
        const int SortOrder = 5150;

        sealed class Row
        {
            public GameObject Root;
            public Text Title;
            public Text Body;
        }

        static CardKeywordPanel _instance;

        readonly List<Row> _rows = new();
        readonly Vector3[] _corners = new Vector3[4];
        RectTransform _canvasRect;
        RectTransform _stack;
        CanvasGroup _group;
        CardView _owner;
        RectTransform _visual;
        bool _aboveNeighbours;

        public static void Show(
            CardView owner, RectTransform visual, IReadOnlyList<CardGlossary.Entry> entries, bool aboveNeighbours)
        {
            if (owner == null || visual == null || entries == null || entries.Count == 0)
            {
                Hide(owner);
                return;
            }

            Ensure().Display(owner, visual, entries, aboveNeighbours);
        }

        public static void Hide(CardView owner)
        {
            if (_instance != null && (_instance._owner == owner || owner == null))
                _instance.Close();
        }

        static CardKeywordPanel Ensure()
        {
            if (_instance != null)
                return _instance;

            var go = new GameObject("CardKeywordPanel", typeof(Canvas), typeof(CanvasScaler));
            DontDestroyOnLoad(go);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortOrder;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _instance = go.AddComponent<CardKeywordPanel>();
            _instance.Build();
            return _instance;
        }

        void Build()
        {
            _canvasRect = (RectTransform)transform;
            var go = new GameObject(
                "Stack", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter), typeof(CanvasGroup));
            go.transform.SetParent(transform, false);
            _stack = go.GetComponent<RectTransform>();
            _stack.anchorMin = _stack.anchorMax = new Vector2(0.5f, 0.5f);
            _stack.sizeDelta = new Vector2(Width, 0f);
            _group = go.GetComponent<CanvasGroup>();
            _group.blocksRaycasts = false;
            _group.interactable = false;
            var layout = go.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            go.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            go.SetActive(false);
        }

        Row CreateRow()
        {
            var plate = UiSkin.Create("Keyword", _stack, "keyword");
            UiSkin.Slice(plate, "keyword", 1.5f);
            var layout = plate.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(18, 18, 12, 14);
            layout.spacing = 3f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            return new Row
            {
                Root = plate.gameObject,
                Title = CreateText(plate.transform, 18, FontStyle.Bold, UiSkin.Gold),
                Body = CreateText(plate.transform, 16, FontStyle.Normal, UiSkin.Cream)
            };
        }

        static Text CreateText(Transform parent, int size, FontStyle style, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.font = UiFonts.Body;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.UpperLeft;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            go.AddComponent<Localization.KeepOriginalText>();
            return text;
        }

        void Display(
            CardView owner, RectTransform visual, IReadOnlyList<CardGlossary.Entry> entries, bool aboveNeighbours)
        {
            _owner = owner;
            _visual = visual;
            _aboveNeighbours = aboveNeighbours;
            while (_rows.Count < entries.Count)
                _rows.Add(CreateRow());

            for (var i = 0; i < _rows.Count; i++)
            {
                var active = i < entries.Count;
                _rows[i].Root.SetActive(active);
                if (!active)
                    continue;

                _rows[i].Title.text = Localization.GameLanguage.Tr(entries[i].Title);
                _rows[i].Title.gameObject.SetActive(!string.IsNullOrEmpty(entries[i].Title));
                _rows[i].Body.text = Localization.GameLanguage.Tr(entries[i].Body);
            }

            _stack.gameObject.SetActive(true);
            _group.alpha = 0f;
            LayoutRebuilder.ForceRebuildLayoutImmediate(_stack);
            Place();
        }

        void Close()
        {
            _owner = null;
            _visual = null;
            _stack.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (!_stack.gameObject.activeSelf)
                return;

            if (_owner == null || _visual == null || !_owner.isActiveAndEnabled)
            {
                Close();
                return;
            }

            _group.alpha = Mathf.MoveTowards(_group.alpha, 1f, Time.unscaledDeltaTime * 9f);
            Place();
        }

        void Place()
        {
            var card = ToCanvas(_visual);
            var rest = ToCanvas((RectTransform)_owner.transform);
            var screen = _canvasRect.rect;
            var height = _stack.rect.height;
            var x = card.xMax + Gap;
            if (x + Width > screen.xMax - ScreenPad)
                x = card.xMin - Gap - Width;

            // 手牌：放在右上方，不盖住旁边的牌；其他地方与牌顶对齐。
            var top = _aboveNeighbours ? rest.yMax + Gap + height : card.yMax;
            top = Mathf.Min(top, screen.yMax - ScreenPad);
            top = Mathf.Max(top, screen.yMin + ScreenPad + height);
            _stack.pivot = new Vector2(0f, 1f);
            _stack.anchoredPosition = new Vector2(x, top);
        }

        Rect ToCanvas(RectTransform target)
        {
            target.GetWorldCorners(_corners);
            var canvas = target.GetComponentInParent<Canvas>();
            var root = canvas != null ? canvas.rootCanvas : null;
            var camera = root == null || root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            var min = Local(RectTransformUtility.WorldToScreenPoint(camera, _corners[0]));
            var max = Local(RectTransformUtility.WorldToScreenPoint(camera, _corners[2]));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        Vector2 Local(Vector2 screenPoint)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screenPoint, null, out var local);
            return local;
        }
    }
}
