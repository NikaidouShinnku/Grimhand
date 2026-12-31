using System;
using System.Collections.Generic;
using Grimhand.Battle.Model;
using Grimhand.Content;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    /// <summary>顶部行动顺序条：卡名在上，出卡者→目标在下；无灰色底板以免挡住加速等按钮。</summary>
    [DisallowMultipleComponent]
    public sealed class BattleActionOrderBarView : MonoBehaviour
    {
        const float EntrySpacing = 14f;
        const int TitleFontSize = 16;
        const int ChipFontSize = 15;
        const float ChipDiscSize = 40f;
        const float TitleLabelHeight = 28f;
        const float RouteLabelHeight = 34f;
        const float NameGapAboveCard = 2f;
        const float RouteGapBelowCard = 5f;

        CardView _cardPrefab;
        CardVisualCatalogSO _catalog;
        CharacterVisualCatalogSO _characterVisuals;
        BattleUiIconCatalogSO _uiIcons;
        Dictionary<string, CardDefinitionSO> _definitions = new();
        RectTransform _panel;
        RectTransform _content;
        ScrollRect _scroll;
        readonly List<EntrySlot> _pool = new();
        bool _built;

        sealed class EntrySlot
        {
            public GameObject Root;
            public CardView Card;
            public Text TitleLabel;
            public RectTransform Chip;
            public Image ChipEdge;
            public Image ChipDisc;
            public Image ChipPortrait;
            public Text ChipLabel;
            public RectTransform Body;
            public Image Plate;
            public Image Flash;
            public Text IndexLabel;
            public CanvasGroup Group;
            public int CardInstanceId;
            public bool IsGhost;
            public bool Triggered;
            public bool Resolved;
            public Color PlateColor;
            /// <summary>相对最终位置的偏移，逐帧收敛到 0，形成“让位 / 插入”的动画。</summary>
            public Vector2 Offset;
            public float Scale = 1f;
            public float FlashAlpha;
        }

        static readonly Color PlayerPlate = new(0.93f, 0.74f, 0.32f, 0.95f);
        static readonly Color EnemyPlate = new(0.72f, 0.16f, 0.18f, 0.95f);
        static readonly Color TriggerColor = new(1f, 0.87f, 0.30f, 1f);
        const float SlideSharpness = 14f;
        const float InsertDrop = -90f;

        int _activeInstanceId;
        readonly HashSet<int> _resolvedInstanceIds = new();

        /// <summary>结算到哪张牌：放大当前牌，已结算的变暗。</summary>
        public void MarkActive(int cardInstanceId)
        {
            if (_activeInstanceId != 0 && _activeInstanceId != cardInstanceId)
                _resolvedInstanceIds.Add(_activeInstanceId);
            _activeInstanceId = cardInstanceId;
            _resolvedInstanceIds.Remove(cardInstanceId);
        }

        public void ClearProgress()
        {
            _activeInstanceId = 0;
            _resolvedInstanceIds.Clear();
        }

        readonly Dictionary<int, Vector2> _previousPositions = new();
        readonly HashSet<int> _previousGhosts = new();

        public void Initialize(
            Transform chromeRoot,
            CardView cardPrefab,
            CardVisualCatalogSO catalog,
            CharacterVisualCatalogSO characterVisuals,
            BattleUiIconCatalogSO uiIcons,
            Dictionary<string, CardDefinitionSO> definitions)
        {
            _cardPrefab = cardPrefab;
            _catalog = catalog;
            _characterVisuals = characterVisuals;
            _uiIcons = uiIcons;
            _definitions = definitions ?? new Dictionary<string, CardDefinitionSO>();
            EnsureBuilt(chromeRoot);
        }

        public RectTransform PanelRect => _panel;

        public RectTransform GetEntryRect(int index)
        {
            if (index < 0 || index >= _pool.Count)
                return null;
            var slot = _pool[index];
            if (slot?.Root == null || !slot.Root.activeSelf)
                return null;
            return slot.Root.transform as RectTransform;
        }

        /// <summary>教程高亮：卡面 + 下方「发起者→目标」整块。</summary>
        public void CollectEntryHighlightRects(int index, List<RectTransform> into)
        {
            if (into == null || index < 0 || index >= _pool.Count)
                return;

            var slot = _pool[index];
            if (slot?.Root == null || !slot.Root.activeSelf)
                return;

            if (slot.Card != null && slot.Card.gameObject.activeSelf)
            {
                var cardRt = slot.Card.transform as RectTransform;
                if (cardRt != null)
                    into.Add(cardRt);
            }

            if (slot.Chip != null)
                into.Add(slot.Chip);

            if (into.Count == 0)
            {
                var root = slot.Root.transform as RectTransform;
                if (root != null)
                    into.Add(root);
            }
        }

        public void SetVisible(bool visible)
        {
            if (_panel != null)
                _panel.gameObject.SetActive(visible);
        }

        public void RefreshEntries(IReadOnlyList<ActionOrderVisualEntry> entries)
        {
            if (!_built || _cardPrefab == null)
                return;

            var count = entries?.Count ?? 0;
            CapturePositions();
            EnsurePool(count);

            for (var i = 0; i < _pool.Count; i++)
            {
                var slot = _pool[i];
                if (i >= count)
                {
                    slot.Root.SetActive(false);
                    continue;
                }

                slot.Root.SetActive(true);
                BindEntry(slot, entries[i]);
            }

            if (_content != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(_content);

            if (_scroll != null && count > 0)
            {
                _scroll.horizontalNormalizedPosition = 0f;
                CenterScrollContentIfNeeded();
            }

            StartTransitions(count);
        }

        void CapturePositions()
        {
            _previousPositions.Clear();
            _previousGhosts.Clear();
            foreach (var slot in _pool)
            {
                if (slot.Root == null || !slot.Root.activeInHierarchy || slot.CardInstanceId == 0)
                    continue;

                _previousPositions[slot.CardInstanceId] = PositionInPanel(slot) + slot.Offset;
                if (slot.IsGhost)
                    _previousGhosts.Add(slot.CardInstanceId);
            }
        }

        Vector2 PositionInPanel(EntrySlot slot) =>
            _panel.InverseTransformPoint(slot.Root.transform.position);

        /// <summary>原有的牌从旧位置滑到新位置；新选的牌从下方插进来并闪一下。</summary>
        void StartTransitions(int count)
        {
            Canvas.ForceUpdateCanvases();
            var hadEntries = _previousPositions.Count > 0;
            for (var i = 0; i < count && i < _pool.Count; i++)
            {
                var slot = _pool[i];
                if (slot.CardInstanceId == 0)
                    continue;

                if (_previousPositions.TryGetValue(slot.CardInstanceId, out var from))
                {
                    slot.Offset = from - PositionInPanel(slot);
                    if (_previousGhosts.Contains(slot.CardInstanceId) && !slot.IsGhost)
                    {
                        slot.Scale = 1.28f;
                        slot.FlashAlpha = 0.9f;
                    }
                }
                else
                {
                    slot.Offset = hadEntries ? new Vector2(0f, InsertDrop) : Vector2.zero;
                    slot.Scale = hadEntries && !slot.IsGhost ? 1.28f : 1f;
                    slot.FlashAlpha = hadEntries && !slot.IsGhost ? 0.9f : 0f;
                }

                ApplySlotMotion(slot);
            }
        }

        void Update()
        {
            if (!_built || _panel == null || !_panel.gameObject.activeInHierarchy)
                return;

            var step = 1f - Mathf.Exp(-SlideSharpness * Time.unscaledDeltaTime);
            foreach (var slot in _pool)
            {
                if (slot.Root == null || !slot.Root.activeSelf)
                    continue;

                slot.Offset = Vector2.Lerp(slot.Offset, Vector2.zero, step);
                var isActive = slot.CardInstanceId != 0 && slot.CardInstanceId == _activeInstanceId;
                slot.Resolved = _resolvedInstanceIds.Contains(slot.CardInstanceId);
                slot.Scale = Mathf.Lerp(slot.Scale, isActive ? 1.14f : 1f, step * 0.7f);
                slot.FlashAlpha = Mathf.Lerp(slot.FlashAlpha, 0f, step * 0.45f);
                ApplySlotMotion(slot);
            }
        }

        static void ApplySlotMotion(EntrySlot slot)
        {
            if (slot.Body == null)
                return;

            slot.Body.anchoredPosition = slot.Offset;
            slot.Body.localScale = new Vector3(slot.Scale, slot.Scale, 1f);
            if (slot.Flash != null)
                slot.Flash.color = new Color(1f, 0.95f, 0.75f, slot.FlashAlpha);

            var pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);
            if (slot.Group != null)
                slot.Group.alpha = slot.IsGhost ? 0.78f + 0.18f * pulse : slot.Resolved ? 0.38f : 1f;
            if (slot.Plate != null)
                slot.Plate.color = slot.Triggered
                    ? Color.Lerp(slot.PlateColor, TriggerColor, 0.35f + 0.65f * pulse)
                    : slot.Resolved ? new Color(0.22f, 0.20f, 0.22f, 1f) : slot.PlateColor;
        }

        void CenterScrollContentIfNeeded()
        {
            if (_scroll == null || _content == null || _scroll.viewport == null)
                return;

            var viewportWidth = _scroll.viewport.rect.width;
            var contentWidth = LayoutUtility.GetPreferredWidth(_content);
            if (contentWidth <= viewportWidth)
            {
                _content.anchorMin = new Vector2(0.5f, 0.5f);
                _content.anchorMax = new Vector2(0.5f, 0.5f);
                _content.pivot = new Vector2(0.5f, 0.5f);
                _content.anchoredPosition = Vector2.zero;
                _scroll.horizontal = false;
            }
            else
            {
                _content.anchorMin = new Vector2(0f, 0.5f);
                _content.anchorMax = new Vector2(0f, 0.5f);
                _content.pivot = new Vector2(0f, 0.5f);
                _content.anchoredPosition = Vector2.zero;
                _scroll.horizontal = true;
                _scroll.horizontalNormalizedPosition = 0f;
            }
        }

        void EnsureBuilt(Transform chromeRoot)
        {
            if (_built || chromeRoot == null || _cardPrefab == null)
                return;

            var stale = chromeRoot.Find("ActionOrderBar");
            if (stale != null)
                Destroy(stale.gameObject);

            _pool.Clear();
            _built = true;

            var panelGo = new GameObject("ActionOrderBar", typeof(RectTransform), typeof(Image));
            panelGo.transform.SetParent(chromeRoot, false);
            _panel = panelGo.GetComponent<RectTransform>();
            var bg = panelGo.GetComponent<Image>();
            bg.color = Color.clear;
            bg.raycastTarget = false;

            BattleUiLayoutRuntimeFix.LayoutActionOrderBar(_panel);
            // 不要压到设置/加速按钮之上
            _panel.SetSiblingIndex(0);

            var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(CanvasGroup));
            scrollGo.transform.SetParent(_panel, false);
            var scrollRt = scrollGo.GetComponent<RectTransform>();
            StretchFull(scrollRt, 4f, 4f, -4f, -4f);
            var scrollGroup = scrollGo.GetComponent<CanvasGroup>();
            // 空白区域不拦截点击；卡牌自身仍可悬停
            scrollGroup.blocksRaycasts = true;
            scrollGroup.interactable = true;
            _scroll = scrollGo.GetComponent<ScrollRect>();
            _scroll.horizontal = true;
            _scroll.vertical = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 24f;

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image));
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var viewportRt = viewportGo.GetComponent<RectTransform>();
            StretchFull(viewportRt, 0f, 0f, 0f, 0f);
            var viewportImg = viewportGo.GetComponent<Image>();
            viewportImg.color = Color.clear;
            viewportImg.raycastTarget = false;
            _scroll.viewport = viewportRt;

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            contentGo.transform.SetParent(viewportGo.transform, false);
            _content = contentGo.GetComponent<RectTransform>();
            _content.anchorMin = new Vector2(0.5f, 0.5f);
            _content.anchorMax = new Vector2(0.5f, 0.5f);
            _content.pivot = new Vector2(0.5f, 0.5f);
            _content.anchoredPosition = Vector2.zero;

            var layout = contentGo.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = EntrySpacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            layout.padding = new RectOffset(4, 4, 0, 0);

            var fitter = contentGo.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            _scroll.content = _content;
        }

        void EnsurePool(int count)
        {
            var cardHeight = BattleUiLayoutRuntimeFix.ScaledOrderBarCardHeight;
            var cardWidth = BattleUiLayoutRuntimeFix.ScaledOrderBarCardWidth;
            var entryHeight = cardHeight + TitleLabelHeight + RouteLabelHeight + NameGapAboveCard + RouteGapBelowCard;

            while (_pool.Count < count)
            {
                var entryGo = new GameObject($"Entry_{_pool.Count}", typeof(RectTransform));
                entryGo.transform.SetParent(_content, false);
                var entryRt = entryGo.GetComponent<RectTransform>();
                entryRt.sizeDelta = new Vector2(cardWidth + 16f, entryHeight);

                var entryLe = entryGo.AddComponent<LayoutElement>();
                entryLe.preferredWidth = cardWidth + 16f;
                entryLe.minWidth = cardWidth + 16f;
                entryLe.preferredHeight = entryHeight;
                entryLe.minHeight = entryHeight;

                var bodyGo = new GameObject("Body", typeof(RectTransform), typeof(CanvasGroup));
                bodyGo.transform.SetParent(entryGo.transform, false);
                var bodyRt = bodyGo.GetComponent<RectTransform>();
                bodyRt.anchorMin = bodyRt.anchorMax = bodyRt.pivot = new Vector2(0.5f, 0.5f);
                bodyRt.sizeDelta = new Vector2(cardWidth + 16f, entryHeight);

                var plate = CreatePlate(bodyRt, "TeamPlate", cardWidth + 14f, cardHeight + 14f);
                UiSkin.Slice(plate, "card_edge", 2f);
                var backing = CreatePlate(bodyRt, "Backing", cardWidth, cardHeight);
                backing.color = new Color(0.07f, 0.055f, 0.07f, 0.92f);
                var card = Instantiate(_cardPrefab, bodyRt);
                CardView.ApplyHandPresentationScale(card, BattleUiLayoutRuntimeFix.ActionOrderBarMiniCardScale);
                CenterCardInEntry(card.transform as RectTransform);

                var titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text));
                titleGo.transform.SetParent(bodyRt, false);
                var titleText = ConfigureLabel(titleGo.GetComponent<Text>(), TitleFontSize, TextAnchor.LowerCenter);
                LayoutTitleAboveCard(titleText, cardWidth, cardHeight);

                var flash = CreatePlate(bodyRt, "InsertFlash", cardWidth, cardHeight);
                flash.color = Color.clear;

                var indexPlate = CreatePlate(bodyRt, "IndexPlate", 24f, 22f);
                indexPlate.color = new Color(0.07f, 0.06f, 0.08f, 0.92f);
                indexPlate.rectTransform.anchoredPosition =
                    new Vector2(-cardWidth * 0.5f + 6f, -cardHeight * 0.5f + 6f);
                var indexGo = new GameObject("Index", typeof(RectTransform), typeof(Text));
                indexGo.transform.SetParent(indexPlate.transform, false);
                var indexText = ConfigureLabel(indexGo.GetComponent<Text>(), 14, TextAnchor.MiddleCenter);
                StretchFull(indexText.rectTransform, 0f, 0f, 0f, 0f);

                _pool.Add(new EntrySlot
                {
                    Body = bodyRt,
                    Plate = plate,
                    Flash = flash,
                    IndexLabel = indexText,
                    Group = bodyGo.GetComponent<CanvasGroup>(),
                    Root = entryGo,
                    Card = card,
                    TitleLabel = titleText
                });
                BuildChip(_pool[_pool.Count - 1], bodyRt, cardWidth, cardHeight);
            }
        }

        static Image CreatePlate(Transform parent, string name, float width, float height)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(width, height);
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        void BindEntry(EntrySlot slot, ActionOrderVisualEntry entry)
        {
            slot.CardInstanceId = entry.Card?.InstanceId ?? 0;
            slot.IsGhost = entry.IsGhost;
            var wasTriggered = slot.Triggered;
            slot.Triggered = !entry.IsHidden && !string.IsNullOrEmpty(entry.TriggeredOrderName);
            if (slot.Triggered && !wasTriggered && !entry.IsGhost && !entry.IsEnemy)
                Grimhand.Presentation.Audio.GameAudioService.Instance.PlayBattleOrderTrigger();
            slot.PlateColor = entry.IsEnemy ? EnemyPlate : PlayerPlate;
            slot.IndexLabel.text = entry.OrderIndex > 0 ? entry.OrderIndex.ToString() : "";

            var cardWidth = BattleUiLayoutRuntimeFix.ScaledOrderBarCardWidth;
            var cardHeight = BattleUiLayoutRuntimeFix.ScaledOrderBarCardHeight;

            var card = entry.Card;
            if (card == null)
            {
                slot.Card.gameObject.SetActive(false);
                slot.TitleLabel.text = "";
                slot.Chip.gameObject.SetActive(false);
                return;
            }

            slot.Card.gameObject.SetActive(true);
            CenterCardInEntry(slot.Card.transform as RectTransform);

            var visual = CardVisualResolver.Resolve(card, _catalog, _characterVisuals, _definitions);
            var title = !string.IsNullOrEmpty(entry.CardTitle)
                ? entry.CardTitle
                : (entry.IsHidden ? "?" : card.DisplayName);
            slot.Card.BindWithCard(
                card,
                visual,
                selected: false,
                polluted: false,
                interactable: false,
                orderBadge: null,
                statsLine: "",
                _uiIcons,
                _characterVisuals,
                onClick: null,
                onHoverEnter: null,
                onHoverExit: null);
            slot.Card.SetOrderBarPresentation(compact: true, hiddenIntent: entry.IsHidden);
            slot.Card.SetOwnerName(entry.OwnerName);

            slot.TitleLabel.text = slot.Triggered ? $"{entry.TriggeredOrderName}·{title}" : title ?? "";
            slot.TitleLabel.color = slot.Triggered ? TriggerColor : Color.white;
            BindChip(slot, entry.Target, entry.IsGhost);
            LayoutTitleAboveCard(slot.TitleLabel, cardWidth, cardHeight);
        }

        static void CenterCardInEntry(RectTransform cardRt)
        {
            if (cardRt == null)
                return;

            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.anchoredPosition = Vector2.zero;
        }

        static void LayoutTitleAboveCard(Text label, float cardWidth, float cardHeight)
        {
            if (label == null)
                return;

            var rt = label.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, cardHeight * 0.5f + NameGapAboveCard);
            rt.sizeDelta = new Vector2(cardWidth + 20f, TitleLabelHeight);
        }

        /// <summary>目标标签：目标的头像 + 名字，边框是目标的识别色。</summary>
        static void BuildChip(EntrySlot slot, RectTransform body, float cardWidth, float cardHeight)
        {
            var plate = UiSkin.Create("Target", body, "chip");
            UiSkin.Slice(plate, "chip", 1.5f);
            slot.Chip = plate.rectTransform;
            slot.Chip.anchorMin = slot.Chip.anchorMax = new Vector2(0.5f, 0.5f);
            slot.Chip.pivot = new Vector2(0.5f, 1f);
            slot.Chip.sizeDelta = new Vector2(cardWidth + 8f, RouteLabelHeight);
            slot.Chip.anchoredPosition = new Vector2(0f, -cardHeight * 0.5f - RouteGapBelowCard);

            slot.ChipEdge = UiSkin.Create("Edge", plate.transform, "chip_edge");
            UiSkin.Slice(slot.ChipEdge, "chip_edge", 1.5f);
            StretchFull(slot.ChipEdge.rectTransform, 0f, 0f, 0f, 0f);

            slot.ChipDisc = UiSkin.Create("Disc", plate.transform, "chip");
            slot.ChipDisc.sprite = CharacterIdentity.Disc;
            var discRt = slot.ChipDisc.rectTransform;
            discRt.anchorMin = discRt.anchorMax = new Vector2(0f, 0.5f);
            discRt.pivot = new Vector2(0.5f, 0.5f);
            discRt.sizeDelta = new Vector2(ChipDiscSize, ChipDiscSize);
            discRt.anchoredPosition = new Vector2(ChipDiscSize * 0.42f, 0f);
            slot.ChipPortrait = UiSkin.Create("Portrait", discRt, "chip");
            slot.ChipPortrait.preserveAspect = true;
            StretchFull(slot.ChipPortrait.rectTransform, 4f, 4f, -4f, -4f);

            var textGo = new GameObject("Name", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(plate.transform, false);
            slot.ChipLabel = ConfigureLabel(textGo.GetComponent<Text>(), ChipFontSize, TextAnchor.MiddleCenter);
        }

        void BindChip(EntrySlot slot, ActionOrderTarget target, bool isGhost)
        {
            slot.Chip.gameObject.SetActive(true);
            var isUnit = target.Kind is ActionOrderTargetKind.Unit or ActionOrderTargetKind.Self;
            var portrait = isUnit ? _characterVisuals?.GetCardPortrait(target.CharacterDefinitionId) : null;
            var color = isUnit
                ? CharacterIdentity.ColorOf(target.CharacterDefinitionId)
                : target.Kind == ActionOrderTargetKind.AllFoes
                    ? new Color(0.86f, 0.52f, 0.20f, 1f)
                    : isGhost ? TriggerColor : new Color(0.42f, 0.38f, 0.42f, 1f);
            slot.ChipDisc.gameObject.SetActive(portrait != null);
            slot.ChipDisc.color = color;
            slot.ChipPortrait.sprite = portrait;
            slot.ChipPortrait.material = MonsterVariantMaterials.Get(target.Variant, portrait);
            slot.ChipEdge.color = color;
            slot.ChipLabel.text = target.Name ?? "";
            slot.ChipLabel.color = target.Kind == ActionOrderTargetKind.Unknown && isGhost ? TriggerColor : UiSkin.Cream;
            StretchFull(slot.ChipLabel.rectTransform, portrait != null ? ChipDiscSize * 0.86f : 6f, 2f, -5f, -2f);
        }

        static Text ConfigureLabel(Text text, int fontSize, TextAnchor alignment)
        {
            if (text == null)
                return null;

            text.font = Grimhand.Presentation.UiFonts.Body;
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.alignment = alignment;
            text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.lineSpacing = 1f;
            text.raycastTarget = false;

            var outline = text.GetComponent<Outline>() ?? text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1.2f, -1.2f);
            return text;
        }

        static void StretchFull(RectTransform rt, float left, float bottom, float right, float top)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(right, top);
        }
    }
}
