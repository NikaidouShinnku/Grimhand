using System;
using System.Collections;
using Grimhand.Battle.Model;
using Grimhand.Battle.Rules;
using Grimhand.Content;
using Grimhand.Expedition;
using Grimhand.Presentation;
using Grimhand.Presentation.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    public sealed class CardView : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        const float NormalScale = 1f;
        const float HoverScale = 1.14f;
        const float ScaleLerpDuration = 0.1f;
        const int CostFontSize = 20;

        static readonly Color SelectedOutlineColor = new(1f, 0.86f, 0.28f, 1f);

        [SerializeField] Image frameImage;
        [SerializeField] Image artImage;
        [SerializeField] Image iconImage;
        [SerializeField] Image pollutedOverlay;
        [SerializeField] Image selectedHighlight;
        [SerializeField] Image selectedOutline;
        [SerializeField] Image costIconImage;
        [SerializeField] Text costText;
        [SerializeField] Text nameText;
        [SerializeField] Text statsText;
        [SerializeField] Text ownerText;
        [SerializeField] Text orderBadgeText;
        [SerializeField] CanvasGroup canvasGroup;
        [SerializeField] Button button;

        const string ScaleRootName = "CardScaleRoot";
        const string LegacyPortraitClipName = "PortraitClip";
        static readonly Vector2 NamePanelAnchorMin = new(0.10f, 0.36f);
        static readonly Vector2 NamePanelAnchorMax = new(0.90f, 0.47f);
        static readonly Vector2 StatsPanelAnchorMin = new(0.10f, 0.06f);
        static readonly Vector2 StatsPanelAnchorMax = new(0.90f, 0.36f);

        const int NameFontSize = 15;
        const int DescriptionFontNormal = 13;
        const int DescriptionFontHover = 15;

        int _instanceId;
        bool _selected;
        bool _hovered;
        Outline _selectionOutlineFx;
        bool _interactable = true;
        /// <summary>行动条等：不可点击，但允许悬停显示效果。</summary>
        bool _orderBarHoverOnly;
        Coroutine _scaleRoutine;
        RectTransform _scaleRoot;
        Action<int> _onClick;
        Action<int> _onQuickStart;
        Action<CardInstanceState, RectTransform> _onHoverEnter;
        Action _onHoverExit;
        Image _ownerBadge;
        Image _ownerDisc;
        Image _ownerRibbon;
        Text _ownerRibbonText;
        Image _compactSkill;
        Sprite _ownerPortrait;
        Sprite _skillArt;
        string _statsBaseLine = "";
        bool _isQuickStart;

        public int InstanceId => _instanceId;
        public CardInstanceState CurrentCard { get; private set; }

        public void SetSelected(bool selected)
        {
            _selected = selected;
            ApplyVisualState(immediate: true);
        }

        public void SetInteractable(bool interactable)
        {
            _interactable = interactable;
            if (button != null)
                button.interactable = interactable;
            if (canvasGroup != null)
            {
                var polluted = pollutedOverlay != null && pollutedOverlay.enabled;
                if (polluted)
                    canvasGroup.alpha = 0.55f;
                else if (!_interactable)
                    canvasGroup.alpha = 0.72f;
                else
                    canvasGroup.alpha = 1f;
            }

            ApplyVisualState(immediate: true);
        }

        void Awake()
        {
            RemoveStaleHoverCanvas();
            EnsureScaleRoot();
            EnsureCardVisuals();
            EnsurePortraitOverlay();
            EnsureLowerPanelLayout();
        }

        public void BindWithCard(
            CardInstanceState card,
            CardVisual visual,
            bool selected,
            bool polluted,
            bool interactable,
            string orderBadge,
            string statsLine,
            BattleUiIconCatalogSO uiIcons,
            CharacterVisualCatalogSO characterVisuals,
            Action<int> onClick,
            Action<CardInstanceState, RectTransform> onHoverEnter,
            Action onHoverExit,
            int? displayCost = null,
            Action<int> onQuickStart = null)
        {
            EnsureScaleRoot();
            EnsureCardVisuals();
            EnsurePortraitOverlay();
            EnsureLowerPanelLayout();

            var wasHovered = _hovered && _instanceId == card.InstanceId;

            CurrentCard = card;
            _instanceId = card.InstanceId;
            _selected = selected;
            _interactable = interactable;
            _orderBarHoverOnly = false;
            _onClick = onClick;
            _onQuickStart = onQuickStart;
            _onHoverEnter = onHoverEnter;
            _onHoverExit = onHoverExit;
            _statsBaseLine = statsLine ?? "";
            _isQuickStart = card != null && card.Keywords != null && card.Keywords.Contains("quick_start");

            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(HandlePrimaryClick);
                button.interactable = interactable;
            }

            // 指针落在卡牌上时仍把滚轮/拖拽交给外层 ScrollRect
            ScrollRectNavigation.WireForwarding(gameObject);

            if (frameImage != null)
            {
                frameImage.enabled = true;
                frameImage.sprite = visual.Frame;
                frameImage.preserveAspect = false;
                frameImage.color = visual.Frame != null ? Color.white : new Color(0.18f, 0.2f, 0.28f, 1f);
            }

            if (artImage != null)
            {
                // 诅咒牌无角色归属：禁止走 GetCardPortrait（空 Id 会落到怪物通用立绘/空图）
                var ownArt = CardArtLibrary.Get(card.DefinitionId);
                Sprite art = null;
                Sprite ownerPortrait = null;
                if (CardRules.IsCurseCard(card))
                {
                    art = visual.Art;
                    if (art == null && uiIcons != null)
                        art = uiIcons.CurseCardArt;
                }
                else
                {
                    var portrait = characterVisuals != null
                        ? characterVisuals.GetCardPortrait(card.OwnerCharacterId)
                        : null;
                    art = ownArt ?? portrait ?? visual.Art;
                    ownerPortrait = portrait;
                }

                artImage.enabled = true;
                artImage.sprite = art;
                artImage.color = art != null ? Color.white : new Color(0.25f, 0.27f, 0.35f, 1f);
                ApplyPortraitPresentation();
                ApplyOwner(CardRules.IsCurseCard(card) ? null : card.OwnerCharacterId, ownerPortrait, ownArt);
            }

            if (iconImage != null)
            {
                iconImage.enabled = visual.Icon != null;
                iconImage.sprite = visual.Icon;
            }

            if (costIconImage != null)
            {
                var energyIcon = uiIcons != null ? uiIcons.EnergyIcon : null;
                costIconImage.sprite = energyIcon;
                costIconImage.enabled = energyIcon != null;
                costIconImage.preserveAspect = true;
                costIconImage.color = Color.white;
                // 略放大费用水晶，便于看清数字
                var costRt = costIconImage.rectTransform;
                costRt.anchorMin = new Vector2(0.01f, 0.82f);
                costRt.anchorMax = new Vector2(0.30f, 1f);
                costRt.offsetMin = Vector2.zero;
                costRt.offsetMax = Vector2.zero;
            }

            if (costText != null)
            {
                var shownCost = displayCost ?? (card != null ? card.Cost : 0);
                if (displayCost.HasValue)
                    costText.text = displayCost.Value.ToString();
                else if (card != null && card.Keywords != null && card.Keywords.Contains("x_cost"))
                    costText.text = "X";
                else
                    costText.text = card.Cost.ToString();

                var baseCost = card?.BaseCost ?? shownCost;
                if (card != null && card.BaseCost == 0 && card.Cost > 0)
                    baseCost = card.Cost;

                costText.fontStyle = FontStyle.Bold;
                costText.fontSize = CostFontSize;
                costText.resizeTextForBestFit = false;

                if (shownCost < baseCost)
                    costText.color = new Color(0.12f, 0.62f, 0.22f, 1f);
                else if (shownCost > baseCost)
                    costText.color = new Color(0.82f, 0.18f, 0.18f, 1f);
                else
                    costText.color = Color.black;
            }

            if (nameText != null)
            {
                var name = CardUpgradeRules.FormatDisplayName(card.DisplayName, card.UpgradeLevel);
                if (polluted)
                    nameText.text = "[污] " + name;
                else if (CardRules.HasEngravingLock(card))
                    nameText.text = "[刻] " + name;
                else
                    nameText.text = name;
                if (card.SpectralRepeatSourceId > 0)
                    nameText.text = "[再战] " + name;
                nameText.color = Color.white;
                nameText.fontStyle = FontStyle.Bold;
                nameText.fontSize = NameFontSize;
            }

            if (statsText != null)
            {
                statsText.gameObject.SetActive(true);
                statsText.supportRichText = true;
                statsText.text = _statsBaseLine;
                statsText.color = new Color(0.95f, 0.92f, 0.86f, 1f);
                statsText.fontStyle = FontStyle.Normal;
                SetDescriptionFont(wasHovered && interactable ? DescriptionFontHover : DescriptionFontNormal);
                statsText.horizontalOverflow = HorizontalWrapMode.Wrap;
                statsText.verticalOverflow = VerticalWrapMode.Truncate;
            }

            if (ownerText != null)
                ownerText.text = "";

            if (orderBadgeText != null)
            {
                var showBadge = selected && !string.IsNullOrEmpty(orderBadge);
                orderBadgeText.gameObject.SetActive(showBadge);
                orderBadgeText.text = orderBadge;
            }

            if (pollutedOverlay != null)
                pollutedOverlay.enabled = polluted;

            if (canvasGroup != null)
            {
                if (polluted)
                    canvasGroup.alpha = 0.55f;
                else if (CardRules.HasEngravingLock(card) || !interactable)
                    canvasGroup.alpha = 0.72f;
                else
                    canvasGroup.alpha = 1f;
            }

            if (button != null)
            {
                button.interactable = interactable;
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(() =>
                {
                    if (!interactable)
                        return;
                    if (_isQuickStart && _onQuickStart != null)
                        _onQuickStart?.Invoke(_instanceId);
                    else
                        _onClick?.Invoke(_instanceId);
                });
            }

            _hovered = wasHovered && interactable;
            ApplyCardDrawOrder();
            ApplyVisualState(immediate: true);
            SyncHoverWithPointer();
        }

        /// <summary>
        /// 牌的归属：右上角大头像（角色色底盘）+ 卡图下沿的角色色名牌。
        /// 玩家先看“谁的牌”，再看是什么牌。
        /// </summary>
        void ApplyOwner(string characterId, Sprite portrait, Sprite skillArt)
        {
            EnsureOwnerWidgets();
            _ownerPortrait = portrait;
            _skillArt = skillArt;
            var color = CharacterIdentity.ColorOf(characterId);
            var showBadge = portrait != null && skillArt != null;
            _ownerDisc.gameObject.SetActive(showBadge);
            _ownerDisc.color = color;
            _ownerBadge.sprite = portrait;
            _compactSkill.gameObject.SetActive(false);
            _ownerRibbon.color = color;
            SetOwnerName(CharacterIdentity.HeroName(characterId));

            if (artImage != null && artImage.transform.parent == _ownerDisc.transform.parent)
            {
                _ownerDisc.transform.SetSiblingIndex(artImage.transform.GetSiblingIndex() + 1);
                _ownerRibbon.transform.SetSiblingIndex(artImage.transform.GetSiblingIndex() + 1);
            }
        }

        /// <summary>怪物牌的名字由战斗界面传入；空则不显示名牌。</summary>
        public void SetOwnerName(string displayName)
        {
            if (_ownerRibbon == null)
                return;

            _ownerRibbon.gameObject.SetActive(!string.IsNullOrEmpty(displayName));
            _ownerRibbonText.text = displayName ?? "";
        }

        void EnsureOwnerWidgets()
        {
            if (_ownerDisc != null)
                return;

            var parent = artImage != null
                ? artImage.transform.parent
                : _scaleRoot != null ? _scaleRoot : transform;
            _ownerDisc = CreateOwnerImage("OwnerDisc", parent, new Vector2(0.625f, 0.715f), new Vector2(1.025f, 0.995f));
            _ownerDisc.sprite = CharacterIdentity.Disc;
            _ownerDisc.preserveAspect = true;
            _ownerBadge = CreateOwnerImage("Portrait", _ownerDisc.transform, new Vector2(0.09f, 0.09f), new Vector2(0.91f, 0.91f));
            _ownerBadge.preserveAspect = true;
            _ownerRibbon = CreateOwnerImage("OwnerRibbon", parent, new Vector2(0.14f, 0.462f), new Vector2(0.86f, 0.545f));
            var edge = _ownerRibbon.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(0.05f, 0.04f, 0.05f, 1f);
            edge.effectDistance = new Vector2(2f, -2f);
            var textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(_ownerRibbon.transform, false);
            _ownerRibbonText = textGo.GetComponent<Text>();
            _ownerRibbonText.font = nameText != null ? nameText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _ownerRibbonText.fontSize = 15;
            _ownerRibbonText.fontStyle = FontStyle.Bold;
            _ownerRibbonText.alignment = TextAnchor.MiddleCenter;
            _ownerRibbonText.color = Color.white;
            _ownerRibbonText.raycastTarget = false;
            _ownerRibbonText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _ownerRibbonText.verticalOverflow = VerticalWrapMode.Overflow;
            var textRt = _ownerRibbonText.rectTransform;
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = textRt.offsetMax = Vector2.zero;
            _compactSkill = CreateOwnerImage("CompactSkill", parent, new Vector2(0.24f, 0.07f), new Vector2(0.76f, 0.44f));
            _compactSkill.preserveAspect = true;
        }

        static Image CreateOwnerImage(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            var rt = image.rectTransform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return image;
        }

        void SyncHoverWithPointer()
        {
            if (!_hovered)
                return;

            var rt = (_scaleRoot != null ? _scaleRoot : transform) as RectTransform;
            if (rt == null)
                return;

            if (UiPointerUtility.IsOverRectTransform(rt, UiPointerUtility.GetEventCamera(rt)))
                return;

            _hovered = false;
            ApplyVisualState(immediate: true);
            _onHoverExit?.Invoke();
        }

        void RemoveStaleHoverCanvas()
        {
            var canvas = GetComponent<Canvas>();
            if (canvas != null && canvas.overrideSorting)
                Destroy(canvas);
        }

        void EnsureCardVisuals()
        {
            EnsureScaleRoot();

            if (selectedHighlight == null)
            {
                foreach (var img in GetComponentsInChildren<Image>(true))
                {
                    if (img.gameObject.name == "SelectedHighlight")
                    {
                        selectedHighlight = img;
                        break;
                    }
                }
            }

            if (selectedHighlight == null)
            {
                var parent = _scaleRoot != null ? _scaleRoot : transform;
                var go = new GameObject("SelectedHighlight", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(parent, false);
                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                selectedHighlight = go.GetComponent<Image>();
                selectedHighlight.color = Color.clear;
                selectedHighlight.raycastTarget = false;
                go.SetActive(false);
            }

            if (_scaleRoot != null)
            {
                selectedHighlight.transform.SetParent(_scaleRoot, false);
                var rt = selectedHighlight.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }

            if (selectedOutline != null)
                selectedOutline.raycastTarget = false;

            EnsurePortraitOverlay();
            EnsureLowerPanelLayout();
        }

        void EnsurePortraitOverlay()
        {
            if (artImage == null)
                return;

            EnsureScaleRoot();
            RemoveLegacyPortraitHierarchy();
            CardPortraitLayout.ApplyProfileOverlay(artImage, _scaleRoot, artImage.sprite);
            ApplyCardDrawOrder();
        }

        void RemoveLegacyPortraitHierarchy()
        {
            if (_scaleRoot == null)
                return;

            var clip = _scaleRoot.Find(LegacyPortraitClipName);
            if (clip == null)
                return;

            if (Application.isPlaying)
                Destroy(clip.gameObject);
            else
                DestroyImmediate(clip.gameObject);
        }

        void ApplyPortraitPresentation()
        {
            if (artImage == null)
                return;

            EnsurePortraitOverlay();
        }

        internal void RefreshPortraitLayout() => ApplyPortraitPresentation();

        void ApplyCardDrawOrder()
        {
            if (_scaleRoot == null)
                EnsureScaleRoot();
            if (_scaleRoot == null)
                return;

            var order = 0;

            if (frameImage != null)
                frameImage.transform.SetSiblingIndex(order++);

            if (artImage != null)
                artImage.transform.SetSiblingIndex(order++);

            if (iconImage != null)
                iconImage.transform.SetSiblingIndex(order++);

            if (costIconImage != null)
            {
                var costRoot = costIconImage.transform.parent;
                if (costRoot != null && costRoot != _scaleRoot)
                    costRoot.SetSiblingIndex(order++);
                else
                    costIconImage.transform.SetSiblingIndex(order++);
            }
            else if (costText != null)
                costText.transform.SetSiblingIndex(order++);

            if (nameText != null)
                nameText.transform.SetSiblingIndex(order++);

            if (statsText != null)
                statsText.transform.SetSiblingIndex(order++);

            if (ownerText != null)
                ownerText.transform.SetSiblingIndex(order++);

            if (orderBadgeText != null)
                orderBadgeText.transform.SetSiblingIndex(order++);

            if (pollutedOverlay != null)
                pollutedOverlay.transform.SetSiblingIndex(order++);

            if (selectedHighlight != null)
                selectedHighlight.transform.SetAsLastSibling();

            if (selectedOutline != null)
                selectedOutline.transform.SetAsLastSibling();
        }

        public static void ApplyHandPresentationScale(CardView view, float scale)
        {
            if (view == null)
                return;

            var width = CardBaseLayoutWidth * scale;
            var height = CardBaseLayoutHeight * scale;
            var rt = view.transform as RectTransform;
            if (rt != null)
            {
                rt.anchorMin = new Vector2(0f, 0.5f);
                rt.anchorMax = new Vector2(0f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(width, height);
            }

            view.EnsureScaleRootForLayout();
            ConfigureScaleRoot(view._scaleRoot);
            if (view._scaleRoot != null)
            {
                view._scaleRoot.localScale = Vector3.one;
                // 手牌贴着屏幕下沿：以底边为轴向上放大
                view._scaleRoot.pivot = HandHoverPivot;
                view._inHand = true;
            }

            var le = view.GetComponent<LayoutElement>() ?? view.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = height;
            le.minWidth = width;
            le.minHeight = height;
            le.flexibleWidth = 0f;
            le.flexibleHeight = 0f;
            view.RefreshPortraitLayout();
        }

        public static void CenterInParent(CardView view)
        {
            if (view == null)
                return;

            var rt = view.transform as RectTransform;
            if (rt == null)
                return;

            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
        }

        public static void ConfigureForRewardPresentation(CardView view, float scale)
        {
            if (view == null)
                return;

            ApplyHandPresentationScaleCentered(view, scale);
            view.EnsureLowerPanelLayout();
            if (view.statsText == null)
                return;

            if (view.nameText != null)
                view.nameText.fontSize = 13;
            view.SetDescriptionFont(12);
            view.statsText.lineSpacing = 1f;
        }

        /// <summary>祭坛强化卡牌列表：放大名称/描述/费用等字号（颜色仍走 BindWithCard）。</summary>
        public static void ConfigureForAltarUpgradePresentation(CardView view)
        {
            if (view == null)
                return;

            view.EnsureLowerPanelLayout();
            if (view.nameText != null)
                view.nameText.fontSize = 18;
            if (view.statsText != null)
            {
                view.SetDescriptionFont(15);
                view.statsText.lineSpacing = 1.05f;
            }

            if (view.ownerText != null)
                view.ownerText.fontSize = 14;
            if (view.costText != null)
                view.costText.fontSize = 20;
        }

        public static void ApplyHandPresentationScaleCentered(CardView view, float scale)
        {
            ApplyHandPresentationScale(view, scale);
            if (view != null && view._scaleRoot != null)
                view._scaleRoot.pivot = GridHoverPivot;
            CenterInParent(view);
        }

        /// <summary>顶部顺序条：隐藏描述/归属，可选隐藏未知意图。</summary>
        public void SetOrderBarPresentation(bool compact, bool hiddenIntent = false)
        {
            if (statsText != null)
                statsText.gameObject.SetActive(!compact);

            if (ownerText != null)
                ownerText.gameObject.SetActive(!compact);

            if (nameText != null)
                nameText.gameObject.SetActive(!compact);

            if (orderBadgeText != null)
                orderBadgeText.gameObject.SetActive(false);

            if (button != null)
            {
                button.interactable = false;
                button.onClick.RemoveAllListeners();
            }

            // 允许悬停读效果（未看破意图由调用方不挂 hover）；不响应点击，且不挡住加速等按钮
            if (canvasGroup != null)
            {
                canvasGroup.blocksRaycasts = true;
                canvasGroup.alpha = 1f;
            }

            // 卡面 Image 仍可悬停；根 Button 关闭射线，减少误挡右上角加速
            if (button != null)
            {
                var g = button.targetGraphic;
                if (g != null)
                    g.raycastTarget = true;
            }

            _interactable = false;
            _orderBarHoverOnly = true;

            // 行动条先回答“轮到谁”：圆框放出牌者立绘，技能图缩到下方。
            if (artImage != null && _ownerPortrait != null)
            {
                artImage.sprite = _ownerPortrait;
                _ownerDisc.gameObject.SetActive(false);
                _compactSkill.sprite = _skillArt;
                _compactSkill.gameObject.SetActive(_skillArt != null && !hiddenIntent);
                _compactSkill.transform.SetAsLastSibling();
            }

            if (!hiddenIntent || artImage == null)
                return;

            // 未看破的意图只露出是谁要出牌，不能让卡图泄露是哪张牌。
            artImage.color = new Color(0.45f, 0.45f, 0.5f, 1f);
            if (frameImage != null)
                frameImage.color = new Color(0.55f, 0.55f, 0.6f, 1f);
        }

        const float CardBaseLayoutWidth = CardPortraitLayout.CardWidth;
        const float CardBaseLayoutHeight = CardPortraitLayout.CardHeight;

        internal void EnsureScaleRootForLayout() => EnsureScaleRoot();

        void EnsureScaleRoot()
        {
            if (_scaleRoot != null)
                return;

            var existing = transform.Find(ScaleRootName) as RectTransform;
            if (existing != null)
            {
                _scaleRoot = existing;
                ConfigureScaleRoot(_scaleRoot);
                return;
            }

            var go = new GameObject(ScaleRootName, typeof(RectTransform));
            _scaleRoot = go.GetComponent<RectTransform>();
            _scaleRoot.SetParent(transform, false);
            ConfigureScaleRoot(_scaleRoot);

            var toMove = new System.Collections.Generic.List<Transform>();
            foreach (Transform child in transform)
            {
                if (child != _scaleRoot)
                    toMove.Add(child);
            }

            foreach (var child in toMove)
                child.SetParent(_scaleRoot, false);

            transform.localScale = Vector3.one;
        }

        static readonly Vector2 HandHoverPivot = new(0.5f, 0.04f);
        static readonly Vector2 GridHoverPivot = new(0.5f, 0.5f);
        static readonly Vector3[] Corners = new Vector3[4];
        readonly System.Collections.Generic.List<MaskableGraphic> _graphics = new();
        bool _unclipped;

        const float HandSpread = 24f;
        const float HandSpreadSpeed = 260f;
        static CardView _hoveredHandCard;
        bool _inHand;

        /// <summary>手牌里有一张放大时，两侧的牌向外让开，头像圆盘不会被放大的牌盖住。</summary>
        void Update()
        {
            if (!_inHand || _scaleRoot == null)
                return;

            if (_hovered)
                _hoveredHandCard = this;
            else if (_hoveredHandCard == this)
                _hoveredHandCard = null;

            var target = 0f;
            var hovered = _hoveredHandCard;
            if (hovered != null && hovered != this && hovered.isActiveAndEnabled
                && hovered.transform.parent == transform.parent)
            {
                target = transform.localPosition.x < hovered.transform.localPosition.x ? -HandSpread : HandSpread;
            }

            var position = _scaleRoot.anchoredPosition;
            if (Mathf.Approximately(position.x, target))
                return;

            position.x = Mathf.MoveTowards(position.x, target, HandSpreadSpeed * Time.unscaledDeltaTime);
            _scaleRoot.anchoredPosition = position;
        }

        /// <summary>悬停放大时暂时脱离列表裁切，放大的卡牌、头像和名牌都完整可见。</summary>
        void SetClipping(bool clipped)
        {
            var unclip = !clipped && IsCenterInsideMask();
            if (_unclipped == unclip)
                return;

            _unclipped = unclip;
            GetComponentsInChildren(true, _graphics);
            foreach (var graphic in _graphics)
            {
                graphic.maskable = !unclip;
                graphic.RecalculateClipping();
            }
        }

        bool IsCenterInsideMask()
        {
            var mask = GetComponentInParent<RectMask2D>();
            if (mask == null)
                return true;

            mask.rectTransform.GetWorldCorners(Corners);
            var min = Corners[0];
            var max = Corners[2];
            ((RectTransform)transform).GetWorldCorners(Corners);
            var center = (Corners[0] + Corners[2]) * 0.5f;
            return center.x > min.x && center.x < max.x && center.y > min.y && center.y < max.y;
        }

        static void ConfigureScaleRoot(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = GridHoverPivot;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;
        }

        void EnsureNameLayout()
        {
            if (nameText == null)
                return;

            var rt = nameText.rectTransform;
            rt.anchorMin = NamePanelAnchorMin;
            rt.anchorMax = NamePanelAnchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            nameText.alignment = TextAnchor.MiddleCenter;
            nameText.horizontalOverflow = HorizontalWrapMode.Wrap;
            nameText.verticalOverflow = VerticalWrapMode.Truncate;
            nameText.fontStyle = FontStyle.Bold;
            nameText.fontSize = NameFontSize;
        }

        /// <summary>短描述用大字，长描述自动缩小到框内。</summary>
        void SetDescriptionFont(int size)
        {
            WrappedTextFitter.Apply(statsText, Mathf.Max(7, size - 5), size + 2);
        }

        internal void EnsureDescriptionLayout()
        {
            if (statsText == null)
                return;

            var rt = statsText.rectTransform;
            rt.anchorMin = StatsPanelAnchorMin;
            rt.anchorMax = StatsPanelAnchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            statsText.alignment = TextAnchor.UpperCenter;
            statsText.horizontalOverflow = HorizontalWrapMode.Wrap;
            statsText.verticalOverflow = VerticalWrapMode.Truncate;
            statsText.supportRichText = true;
            SetDescriptionFont(DescriptionFontNormal);
            statsText.fontStyle = FontStyle.Normal;
            statsText.color = new Color(0.95f, 0.92f, 0.86f, 1f);
        }

        void EnsureLowerPanelLayout()
        {
            EnsureNameLayout();
            EnsureDescriptionLayout();
        }

        void ApplyVisualState(bool immediate = false)
        {
            if (canvasGroup != null && CurrentCard?.SpectralRepeatSourceId > 0)
                canvasGroup.alpha = _interactable ? 0.68f : 0.45f;
            // 不用半透明白框盖住卡面；选中改用描边高亮
            if (selectedHighlight != null)
                selectedHighlight.gameObject.SetActive(false);

            if (selectedOutline != null)
                selectedOutline.gameObject.SetActive(false);

            EnsureSelectionOutlineFx();
            if (_selectionOutlineFx != null)
            {
                _selectionOutlineFx.enabled = _selected;
                if (_selected)
                {
                    _selectionOutlineFx.effectColor = SelectedOutlineColor;
                    _selectionOutlineFx.effectDistance = new Vector2(5f, -5f);
                }
            }

            if (statsText != null)
            {
                SetDescriptionFont(_hovered ? DescriptionFontHover : DescriptionFontNormal);
                statsText.text = _statsBaseLine;
            }

            SetClipping(!_hovered);
            var targetScale = _hovered ? HoverScale : NormalScale;
            if (_scaleRoutine != null)
            {
                StopCoroutine(_scaleRoutine);
                _scaleRoutine = null;
            }

            EnsureScaleRoot();
            var scaleTarget = _scaleRoot != null ? _scaleRoot : transform as RectTransform;

            if (immediate)
                scaleTarget.localScale = Vector3.one * targetScale;
            else
                _scaleRoutine = StartCoroutine(LerpScale(scaleTarget, targetScale));
        }

        void EnsureSelectionOutlineFx()
        {
            var target = frameImage != null ? frameImage.gameObject : gameObject;
            if (_selectionOutlineFx != null && _selectionOutlineFx.gameObject == target)
                return;

            _selectionOutlineFx = target.GetComponent<Outline>();
            if (_selectionOutlineFx == null)
                _selectionOutlineFx = target.AddComponent<Outline>();
            _selectionOutlineFx.useGraphicAlpha = true;
            _selectionOutlineFx.effectColor = SelectedOutlineColor;
            _selectionOutlineFx.effectDistance = new Vector2(5f, -5f);
            _selectionOutlineFx.enabled = false;
        }

        IEnumerator LerpScale(RectTransform scaleTarget, float targetScale)
        {
            var start = scaleTarget.localScale.x;
            var elapsed = 0f;
            while (elapsed < ScaleLerpDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                var t = Mathf.Clamp01(elapsed / ScaleLerpDuration);
                var s = Mathf.Lerp(start, targetScale, t);
                scaleTarget.localScale = new Vector3(s, s, 1f);
                yield return null;
            }

            scaleTarget.localScale = Vector3.one * targetScale;
            _scaleRoutine = null;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (button != null)
                return;

            HandlePrimaryClick();
        }

        void HandlePrimaryClick()
        {
            if (!IsInteractable())
                return;

            if (_isQuickStart && _onQuickStart != null)
                _onQuickStart?.Invoke(_instanceId);
            else
                _onClick?.Invoke(_instanceId);
        }

        bool IsInteractable() => _interactable && (button == null || button.interactable);

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_hovered)
                return;

            var allowHover = IsInteractable() || (_orderBarHoverOnly && _onHoverEnter != null);
            if (!allowHover)
                return;

            _hovered = true;
            if (IsInteractable())
            {
                ApplyVisualState();
                GameAudioService.Instance.PlayBattleCardHover();
            }

            if (CurrentCard != null)
                _onHoverEnter?.Invoke(CurrentCard, transform as RectTransform);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (!_hovered)
                return;

            _hovered = false;
            if (IsInteractable())
                ApplyVisualState();
            _onHoverExit?.Invoke();
        }
    }
}
