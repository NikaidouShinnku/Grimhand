using System;
using System.Collections.Generic;
using Grimhand.Battle.Consumables;
using Grimhand.Battle.Planning;
using Grimhand.Battle.Model;
using Grimhand.Battle.Rules;
using Grimhand.Content;
using Grimhand.Core;
using Grimhand.Expedition;
using Grimhand.Expedition.Model;
using Grimhand.Presentation;
using Grimhand.Presentation.Audio;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    public sealed class BattleScreenView : MonoBehaviour
    {
        [Header("HUD")]
        [SerializeField] Text titleText;
        [SerializeField] Text subtitleText;
        [SerializeField] Image hudEnergyIcon;
        [SerializeField] Text energyValueText;

        [Header("Battlefield")]
        [SerializeField] CombatantSlotView[] playerSlots = new CombatantSlotView[3];
        [SerializeField] CombatantSlotView[] enemySlots = new CombatantSlotView[3];

        [Header("Panels")]
        [SerializeField] HandPanelView handPanel;
        [SerializeField] Text enemyIntentText;
        [SerializeField] GameObject enemyIntentPanel;
        [SerializeField] Text selectedQueueText;
        [SerializeField] GameObject selectedQueuePanel;
        [SerializeField] Text targetPromptText;
        [SerializeField] GameObject targetPromptPanel;

        [Header("Actions")]
        [SerializeField] Button confirmButton;
        [SerializeField] Button skipButton;
        [SerializeField] Button restartButton;
        [SerializeField] Text restartButtonLabel;

        [Header("Tooltip")]
        [SerializeField] GameObject keywordTooltipPanel;
        [SerializeField] Text keywordTooltipText;
        RectTransform _keywordTooltipAnchor;
        float _keywordTooltipLeftAt = -1f;
        const float KeywordTooltipStaleHideSeconds = 1f;

        [Header("Expedition Overlay")]
        [SerializeField] GameObject expeditionOverlay;
        [SerializeField] GameObject routeSelectPanel;
        [SerializeField] Transform routeButtonRoot;
        [SerializeField] Button routeButtonPrefab;
        [SerializeField] Text routeHeaderText;
        [SerializeField] GameObject runEndPanel;
        [SerializeField] Text runEndTitleText;
        [SerializeField] Text runEndBodyText;
        [SerializeField] Button runRestartButton;
        RectTransform _runEndStatsRow;
        Text _runEndXpValueText;
        Text _runEndGoldValueText;
        Image _runEndXpIcon;
        Image _runEndGoldIcon;

        readonly List<Button> _routeButtons = new();
        BattleActiveCardBanner _activeCardBanner;
        BattleInventoryPanelView _inventoryPanel;
        ConsumableReplaceOverlayView _consumableReplaceOverlay;
        CardDeckReplaceOverlayView _cardDeckReplaceOverlay;
        CardPackPickOverlayView _cardPackPickOverlay;
        ExpeditionAltarOverlayView _altarOverlay;
        ConsumableVisualCatalogSO _consumableCatalog;
        BattleTurnDetailPanelView _turnDetailPanel;
        ExpeditionMapPanelView _mapPanel;
        ExpeditionNodeInteractOverlayView _nodeInteractOverlay;
        ExpeditionEventInteractSequenceView _eventSequenceOverlay;
        BattleBackgroundView _backgroundView;
        ExpeditionPostBattleOverlayView _postBattleOverlay;
        ExpeditionShopOverlayView _shopOverlay;
        TutorialCoachOverlayView _tutorialCoach;
        FelskullBattleChoiceView _felskullChoice;
        PsionicScryOverlayView _psionicScryOverlay;
        BerserkerBattlePanel _berserkerPanel;
        Button _inventoryButton;
        Button _turnLogButton;
        Button _mapButton;
        Button _codexButton;
        CardCodexOverlayView _codexOverlay;
        Button _dummyPlayButton;
        Button _monsterSpawnButton;
        MonsterSpawnOverlayView _monsterSpawnOverlay;
        BattleActionOrderBarView _actionOrderBar;
        BattlePresentationSpeedToggleView _presentationSpeedToggle;
        Button _settingsButton;
        Button _targetCancelBackdrop;
        Text _inventoryFallbackLabel;
        System.Action _onOpenSettings;

        BattleSession _session;
        System.Func<bool> _presentationBusy;
        string _damagePreviewCombatantId;
        CardVisualCatalogSO _catalog;
        CharacterVisualCatalogSO _characterVisuals;
        RelicVisualCatalogSO _relicCatalog;
        BattleUiIconCatalogSO _uiIcons;
        Dictionary<string, CardDefinitionSO> _definitions = new();
        bool _battleBgmActive;

        /// <summary>局内完整测试工具：假人出牌 / 测试怪物。正式 Demo 关闭。</summary>
        static readonly bool EnableBattleDevTools = false;
        /// <summary>训练场开放图鉴（加手牌/领遗物），便于内容测试。</summary>
        static readonly bool EnableTrainingGroundCodex = false;
        bool _battleDevToolsSuppressed;

        static readonly FormationSlot[] SlotOrder =
        {
            FormationSlot.Front,
            FormationSlot.Middle,
            FormationSlot.Back
        };

        public CardView HandCardPrefab => handPanel != null ? handPanel.CardPrefab : null;

        public void Initialize(
            BattleSession session,
            CardVisualCatalogSO catalog,
            CharacterVisualCatalogSO characterVisuals,
            BattleUiIconCatalogSO uiIcons,
            Dictionary<string, CardDefinitionSO> definitions,
            RelicVisualCatalogSO relicCatalog = null,
            ConsumableVisualCatalogSO consumableCatalog = null)
        {
            _session = session;
            _catalog = catalog;
            _characterVisuals = characterVisuals;
            _uiIcons = uiIcons;
            _relicCatalog = relicCatalog;
            _consumableCatalog = consumableCatalog;
            _definitions = definitions ?? new Dictionary<string, CardDefinitionSO>();

            ConfigureBattlefieldSlots();

            confirmButton.onClick.AddListener(() => _session?.CommitPlan());
            skipButton.onClick.AddListener(() => _session?.SkipTurn());
            restartButton.onClick.AddListener(() => _session?.RestartRunOrBattle());
            runRestartButton.onClick.AddListener(() => _session?.ReturnToCampOrRestart());
            if (confirmButton != null)
                UiAudioHooks.WireButton(confirmButton);
            if (skipButton != null)
                UiAudioHooks.WireButton(skipButton);
            if (restartButton != null)
                UiAudioHooks.WireButton(restartButton);
            if (runRestartButton != null)
                UiAudioHooks.WireButton(runRestartButton);

            foreach (var slot in playerSlots)
            {
                slot?.SetSelectHandler(id => _session?.AssignTarget(id));
                slot?.SetHoverPreviewCallbacks(OnDamagePreviewEnter, OnDamagePreviewExit);
            }

            foreach (var slot in enemySlots)
            {
                slot?.SetSelectHandler(id => _session?.AssignTarget(id));
                slot?.SetHoverPreviewCallbacks(OnDamagePreviewEnter, OnDamagePreviewExit);
            }

            HideKeywordTooltip();
            ConfigureKeywordTooltipRaycast();
            EnsureTargetPromptPresentation();
            ApplyTypographyPolish();
            ResolveHudReferences();
            BattleUiLayoutRuntimeFix.ApplyIfNeeded(transform);
            EnsurePlanningEnergyHud();
            EnsureInventoryHud();
            EnsureTurnLogHud();
            EnsureMapHud();
            if (EnableTrainingGroundCodex || EnableBattleDevTools)
                EnsureCodexHud();
            if (EnableBattleDevTools)
                EnsureDummyPlayHud();
            else
                SuppressDummyMonsterTools();

            EnsurePresentationSpeedHud();
            EnsureSettingsHud();
            EnsureExpeditionPresentation();
            ApplyPlanningButtonIcons();
            CombatantTooltipLayer.GetOrCreate(transform);
            EnsureActiveCardBanner();
            EnsureActionOrderBar();

            if (GetComponent<BattleUiBootstrap>() == null)
                gameObject.AddComponent<BattleUiBootstrap>();
        }

        public void BindOpenSettings(System.Action onOpenSettings) => _onOpenSettings = onOpenSettings;

        public void SetPresentationBusyCheck(System.Func<bool> check) => _presentationBusy = check;

        void EnsureActiveCardBanner()
        {
            if (_activeCardBanner != null || handPanel == null)
                return;

            var prefab = handPanel.CardPrefab;
            if (prefab == null)
                return;

            _activeCardBanner = gameObject.AddComponent<BattleActiveCardBanner>();
            _activeCardBanner.Initialize(
                _session,
                prefab,
                _catalog,
                _characterVisuals,
                _uiIcons,
                _definitions,
                transform);
        }

        int _orderPreviewCardId;

        void EnsureActionOrderBar()
        {
            if (_actionOrderBar != null || handPanel == null)
                return;

            var prefab = handPanel.CardPrefab;
            if (prefab == null)
                return;

            var chromeRoot = BattleUiLayoutRuntimeFix.GetHudChromeRoot(transform) ?? transform;
            _actionOrderBar = gameObject.AddComponent<BattleActionOrderBarView>();
            _actionOrderBar.Initialize(
                chromeRoot,
                prefab,
                _catalog,
                _characterVisuals,
                _uiIcons,
                _definitions,
                ShowKeywordTooltip,
                HideKeywordTooltip);
            BattleUiLayoutRuntimeFix.EnsureInteractiveHudAboveActionOrderBar(chromeRoot);
        }

        public void ShowActiveCard(int cardInstanceId)
        {
            _activeCardBanner?.Show(cardInstanceId);
            _actionOrderBar?.MarkActive(cardInstanceId);
        }

        public void HideActiveCard() =>
            _activeCardBanner?.Hide();

        void ApplyPlanningButtonIcons()
        {
            if (restartButton != null)
                restartButton.gameObject.SetActive(false);

            if (_uiIcons == null)
                return;

            if (!ShouldShowBattlePlanningChrome())
                return;

            PlanningActionButtonStyle.Apply(confirmButton, _uiIcons.UiButton1, "出牌");
            PlanningActionButtonStyle.Apply(skipButton, _uiIcons.UiButton2, "空过");

            if (skipButton != null)
            {
                skipButton.gameObject.SetActive(true);
                skipButton.transform.SetSiblingIndex(0);
            }

            if (confirmButton != null)
            {
                confirmButton.gameObject.SetActive(true);
                confirmButton.transform.SetSiblingIndex(1);
            }

            var actions = transform.Find("HudChromeRoot/PlanningActionsRight")
                ?? transform.Find("PlanningActionsRight");
            BattleUiLayoutRuntimeFix.FixActionBarPublic(actions?.Find("ActionBar"));
        }

        void ResolveHudReferences()
        {
            if (energyValueText == null)
            {
                energyValueText = transform.Find("HudChromeRoot/EnergyHud/EnergyRow/EnergyValue")?.GetComponent<Text>()
                    ?? transform.Find("EnergyHud/EnergyRow/EnergyValue")?.GetComponent<Text>()
                    ?? transform.Find("PlanningInfoLeft/EnergyRow/EnergyValue")?.GetComponent<Text>()
                    ?? transform.Find("PlanningBar/EnergyRow/EnergyValue")?.GetComponent<Text>();
            }

            if (hudEnergyIcon == null)
            {
                hudEnergyIcon = transform.Find("HudChromeRoot/EnergyHud/EnergyRow/EnergyIcon")?.GetComponent<Image>()
                    ?? transform.Find("EnergyHud/EnergyRow/EnergyIcon")?.GetComponent<Image>()
                    ?? transform.Find("PlanningInfoLeft/EnergyRow/EnergyIcon")?.GetComponent<Image>()
                    ?? transform.Find("PlanningBar/EnergyIcon")?.GetComponent<Image>();
            }

            if (titleText == null)
            {
                titleText = transform.Find("HudChromeRoot/PlanningInfoLeft/Title")?.GetComponent<Text>()
                    ?? transform.Find("PlanningInfoLeft/Title")?.GetComponent<Text>()
                    ?? transform.Find("PlanningBar/Title")?.GetComponent<Text>();
            }
        }

        Transform HudRoot => BattleUiLayoutRuntimeFix.GetHudChromeRoot(transform) ?? transform;

        void ApplyTypographyPolish()
        {
            if (titleText != null)
                titleText.fontSize = Mathf.Max(titleText.fontSize, 24);
            if (subtitleText != null)
                subtitleText.fontSize = Mathf.Max(subtitleText.fontSize, 16);
            if (enemyIntentText != null)
                enemyIntentText.fontSize = Mathf.Max(enemyIntentText.fontSize, 17);
            if (targetPromptText != null)
                targetPromptText.fontSize = Mathf.Max(targetPromptText.fontSize, 19);
            if (selectedQueueText != null)
                selectedQueueText.fontSize = Mathf.Max(selectedQueueText.fontSize, 14);
            if (keywordTooltipText != null)
                keywordTooltipText.fontSize = Mathf.Max(keywordTooltipText.fontSize, 16);
            if (energyValueText != null)
                energyValueText.fontSize = Mathf.Max(energyValueText.fontSize, 24);
            FixEnergyIconLayout(hudEnergyIcon);
        }

        public static void FixEnergyIconLayout(Image icon)
        {
            if (icon == null)
                return;

            const float size = 56f;
            var le = icon.GetComponent<LayoutElement>() ?? icon.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = size;
            le.preferredHeight = size;
            le.minWidth = size;
            le.minHeight = size;
            le.flexibleWidth = 0f;
            le.flexibleHeight = 0f;

            var rt = icon.rectTransform;
            rt.sizeDelta = new Vector2(size, size);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
        }

        void EnsurePlanningEnergyHud()
        {
            ResolveHudReferences();

            var info = transform.Find("PlanningInfoLeft") ?? transform.Find("PlanningBar");
            var legacyGoldRow = info?.Find("GoldRow");
            if (legacyGoldRow != null)
                Destroy(legacyGoldRow.gameObject);

            var legacyEnergyRow = info?.Find("EnergyRow") as RectTransform;

            var energyHud = HudRoot.Find("EnergyHud") as RectTransform;
            if (energyHud == null)
            {
                var hudGo = new GameObject("EnergyHud", typeof(RectTransform), typeof(Image));
                hudGo.transform.SetParent(HudRoot, false);
                energyHud = hudGo.GetComponent<RectTransform>();
            }

            ApplyEnergyHudPlate(energyHud.GetComponent<Image>());

            var energyRow = energyHud.Find("EnergyRow") as RectTransform;
            if (energyRow == null)
            {
                if (legacyEnergyRow != null)
                {
                    energyRow = legacyEnergyRow;
                    energyRow.SetParent(energyHud, false);
                }
                else
                {
                    var rowGo = new GameObject("EnergyRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
                    rowGo.transform.SetParent(energyHud, false);
                    energyRow = rowGo.GetComponent<RectTransform>();
                }
            }

            energyRow.anchorMin = Vector2.zero;
            energyRow.anchorMax = Vector2.one;
            energyRow.pivot = new Vector2(0.5f, 0.5f);
            energyRow.offsetMin = new Vector2(10f, 8f);
            energyRow.offsetMax = new Vector2(-10f, -8f);
            energyRow.gameObject.SetActive(true);

            var layout = energyRow.GetComponent<HorizontalLayoutGroup>()
                ?? energyRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            if (hudEnergyIcon == null && legacyEnergyRow != null)
                hudEnergyIcon = legacyEnergyRow.Find("EnergyIcon")?.GetComponent<Image>();
            if (energyValueText == null && legacyEnergyRow != null)
                energyValueText = legacyEnergyRow.Find("EnergyValue")?.GetComponent<Text>();

            if (hudEnergyIcon == null)
            {
                var iconGo = new GameObject("EnergyIcon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(energyRow, false);
                hudEnergyIcon = iconGo.GetComponent<Image>();
            }

            if (hudEnergyIcon != null)
            {
                hudEnergyIcon.transform.SetParent(energyRow, false);
                hudEnergyIcon.transform.SetAsFirstSibling();
                hudEnergyIcon.gameObject.SetActive(true);
                ApplyEnergyIconSprite();
                FixEnergyIconLayout(hudEnergyIcon);
            }

            if (energyValueText == null)
            {
                var textGo = new GameObject("EnergyValue", typeof(RectTransform), typeof(Text));
                textGo.transform.SetParent(energyRow, false);
                energyValueText = textGo.GetComponent<Text>();
                energyValueText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                energyValueText.alignment = TextAnchor.MiddleLeft;
            }

            if (energyValueText != null)
            {
                if (energyValueText.transform.parent != energyRow)
                    energyValueText.transform.SetParent(energyRow, false);
                energyValueText.gameObject.SetActive(true);
                energyValueText.fontSize = Mathf.Max(energyValueText.fontSize, 28);
                energyValueText.fontStyle = FontStyle.Bold;
                energyValueText.color = Color.white;
                energyValueText.raycastTarget = false;
            }

            if (legacyEnergyRow != null && legacyEnergyRow != energyRow)
                legacyEnergyRow.gameObject.SetActive(false);

            BattleUiLayoutRuntimeFix.LayoutEnergyHud(energyHud);
            LayoutRebuilder.ForceRebuildLayoutImmediate(energyRow);
        }

        void ApplyEnergyHudPlate(Image hudBg)
        {
            if (hudBg == null)
                return;

            hudBg.raycastTarget = false;
            var plate = _uiIcons != null ? _uiIcons.UiButton5 : null;
            if (plate != null)
            {
                hudBg.sprite = plate;
                hudBg.type = Image.Type.Simple;
                hudBg.preserveAspect = false;
                hudBg.color = Color.white;
            }
            else
            {
                // 无美术底板时不加自制半透明虚影框，只留水晶+数字
                hudBg.sprite = null;
                hudBg.color = Color.clear;
            }
        }

        void EnsureInventoryHud()
        {
            if (_inventoryButton == null)
            {
                var go = new GameObject("InventoryButton", typeof(RectTransform), typeof(Image), typeof(Button));
                go.transform.SetParent(HudRoot, false);

                var img = go.GetComponent<Image>();
                img.color = new Color(0.14f, 0.15f, 0.2f, 0.96f);
                img.raycastTarget = true;

                var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
                labelGo.transform.SetParent(go.transform, false);
                _inventoryFallbackLabel = labelGo.GetComponent<Text>();
                _inventoryFallbackLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                _inventoryFallbackLabel.fontSize = 18;
                _inventoryFallbackLabel.fontStyle = FontStyle.Bold;
                _inventoryFallbackLabel.alignment = TextAnchor.MiddleCenter;
                _inventoryFallbackLabel.color = new Color(0.92f, 0.94f, 0.98f, 1f);
                _inventoryFallbackLabel.text = "包";
                _inventoryFallbackLabel.raycastTarget = false;
                var labelRt = labelGo.GetComponent<RectTransform>();
                labelRt.anchorMin = Vector2.zero;
                labelRt.anchorMax = Vector2.one;
                labelRt.offsetMin = Vector2.zero;
                labelRt.offsetMax = Vector2.zero;

                _inventoryButton = go.GetComponent<Button>();
                _inventoryButton.targetGraphic = img;
                _inventoryButton.onClick.AddListener(ToggleInventoryPanel);

                _inventoryPanel = gameObject.AddComponent<BattleInventoryPanelView>();
                _inventoryPanel.Initialize(
                    _session,
                    transform,
                    handPanel?.CardPrefab,
                    _catalog,
                    _characterVisuals,
                    _relicCatalog,
                    _consumableCatalog,
                    _uiIcons,
                    _definitions);
                _inventoryPanel.OnConsumableUseStarted += () =>
                {
                    _inventoryPanel.Hide();
                    Refresh();
                };
            }

            if (_consumableReplaceOverlay == null)
            {
                _consumableReplaceOverlay = gameObject.AddComponent<ConsumableReplaceOverlayView>();
                _consumableReplaceOverlay.Initialize(_session, transform, _consumableCatalog, _uiIcons);
            }

            if (_cardDeckReplaceOverlay == null)
            {
                _cardDeckReplaceOverlay = gameObject.AddComponent<CardDeckReplaceOverlayView>();
                _cardDeckReplaceOverlay.Initialize(
                    _session,
                    transform,
                    handPanel?.CardPrefab,
                    _catalog,
                    _characterVisuals,
                    _uiIcons,
                    _definitions);
            }

            if (_cardPackPickOverlay == null)
            {
                _cardPackPickOverlay = gameObject.AddComponent<CardPackPickOverlayView>();
                _cardPackPickOverlay.Initialize(
                    _session,
                    transform,
                    _uiIcons,
                    handPanel?.CardPrefab,
                    _catalog,
                    _characterVisuals,
                    _definitions);
            }

            if (_altarOverlay == null)
            {
                _altarOverlay = gameObject.AddComponent<ExpeditionAltarOverlayView>();
                _altarOverlay.Initialize(
                    _session,
                    transform,
                    handPanel?.CardPrefab,
                    _catalog,
                    _characterVisuals,
                    _uiIcons,
                    _definitions);
            }

            _altarOverlay.UiStateChanged -= OnAltarUiStateChanged;
            _altarOverlay.UiStateChanged += OnAltarUiStateChanged;

            ApplyInventoryButtonLayout();
        }

        void OnAltarUiStateChanged()
        {
            EnsureTutorialCoach();
            TutorialCoachDriver.TryShow(_session, this, _tutorialCoach);
        }

        void EnsureTurnLogHud()
        {
            if (_turnLogButton != null)
                return;

            var go = new GameObject("TurnLogButton", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(HudRoot, false);

            var img = go.GetComponent<Image>();
            img.color = new Color(0.14f, 0.15f, 0.2f, 0.96f);
            img.raycastTarget = true;

            _turnLogButton = go.GetComponent<Button>();
            _turnLogButton.targetGraphic = img;
            _turnLogButton.onClick.AddListener(ToggleTurnDetailPanel);

            _turnDetailPanel = gameObject.AddComponent<BattleTurnDetailPanelView>();
            _turnDetailPanel.Initialize(_session, transform, _uiIcons);
            ApplyTurnLogButtonLayout();
        }

        void SuppressDummyMonsterTools()
        {
            if (_battleDevToolsSuppressed
                && _dummyPlayButton == null
                && _monsterSpawnButton == null)
            {
                if (_monsterSpawnOverlay != null && _monsterSpawnOverlay.IsOpen)
                    _monsterSpawnOverlay.Hide();
                return;
            }

            HideNamedHudControl("DummyPlayButton", ref _dummyPlayButton);
            HideNamedHudControl("MonsterSpawnButton", ref _monsterSpawnButton);
            if (_monsterSpawnOverlay != null && _monsterSpawnOverlay.IsOpen)
                _monsterSpawnOverlay.Hide();
            _battleDevToolsSuppressed = true;
        }

        void SuppressBattleDevTools()
        {
            SuppressDummyMonsterTools();
            if (!EnableTrainingGroundCodex)
            {
                HideNamedHudControl("CodexButton", ref _codexButton);
                if (_codexOverlay != null && _codexOverlay.IsOpen)
                    _codexOverlay.Hide();
            }
        }

        void HideNamedHudControl(string objectName, ref Button button)
        {
            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                button.interactable = false;
                button.gameObject.SetActive(false);
                Destroy(button.gameObject);
                button = null;
                return;
            }

            Transform existing = null;
            if (HudRoot != null)
                existing = HudRoot.Find(objectName);
            if (existing == null)
                existing = transform.Find("HudChromeRoot/" + objectName);
            if (existing == null)
            {
                foreach (var t in GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name == objectName)
                    {
                        existing = t;
                        break;
                    }
                }
            }

            if (existing == null)
                return;

            var btn = existing.GetComponent<Button>();
            if (btn != null)
            {
                btn.onClick.RemoveAllListeners();
                btn.interactable = false;
            }

            var img = existing.GetComponent<Image>();
            if (img != null)
                img.raycastTarget = false;
            existing.gameObject.SetActive(false);
            Destroy(existing.gameObject);
        }

        void EnsureCodexHud()
        {
            if (!EnableTrainingGroundCodex && !EnableBattleDevTools)
            {
                SuppressBattleDevTools();
                return;
            }

            if (_codexButton != null)
                return;

            var go = new GameObject("CodexButton", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(HudRoot, false);

            var img = go.GetComponent<Image>();
            img.color = new Color(0.18f, 0.12f, 0.22f, 0.96f);
            img.raycastTarget = true;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(go.transform, false);
            var label = labelGo.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 16;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = new Color(0.95f, 0.88f, 1f, 1f);
            label.text = "图鉴";
            label.raycastTarget = false;
            var labelRt = labelGo.GetComponent<RectTransform>();
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = Vector2.zero;
            labelRt.offsetMax = Vector2.zero;

            _codexButton = go.GetComponent<Button>();
            _codexButton.targetGraphic = img;
            _codexButton.onClick.AddListener(ToggleCodexPanel);

            _codexOverlay = gameObject.GetComponent<CardCodexOverlayView>()
                            ?? gameObject.AddComponent<CardCodexOverlayView>();
            _codexOverlay.Initialize(
                transform,
                handPanel?.CardPrefab,
                _catalog,
                _characterVisuals,
                _uiIcons,
                _definitions,
                OnCodexCardAddToHand,
                titleHint: null,
                closeOnSelect: true,
                relicCatalog: _relicCatalog,
                onGrantRelic: OnCodexGrantRelic,
                consumableCatalog: _consumableCatalog,
                onGrantConsumable: OnCodexGrantConsumable);

            ApplyCodexButtonLayout();
        }

        void EnsureDummyPlayHud()
        {
            if (!EnableBattleDevTools)
            {
                SuppressBattleDevTools();
                return;
            }

            if (_dummyPlayButton != null)
            {
                EnsureMonsterSpawnHud();
                return;
            }

            EnsureCodexHud();

            var parent = _codexButton != null ? _codexButton.transform.parent : HudRoot;
            var go = new GameObject("DummyPlayButton", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var img = go.GetComponent<Image>();
            img.color = new Color(0.22f, 0.14f, 0.1f, 0.96f);
            img.raycastTarget = true;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(go.transform, false);
            var label = labelGo.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 15;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = new Color(1f, 0.9f, 0.75f, 1f);
            label.text = "假人出牌";
            label.raycastTarget = false;
            var labelRt = labelGo.GetComponent<RectTransform>();
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = Vector2.zero;
            labelRt.offsetMax = Vector2.zero;

            _dummyPlayButton = go.GetComponent<Button>();
            _dummyPlayButton.targetGraphic = img;
            _dummyPlayButton.onClick.AddListener(ToggleDummyPlayPanel);

            ApplyDummyPlayButtonLayout();
            go.SetActive(false);

            EnsureMonsterSpawnHud();
        }

        void EnsureMonsterSpawnHud()
        {
            if (!EnableBattleDevTools)
            {
                SuppressBattleDevTools();
                return;
            }

            if (_monsterSpawnButton != null)
                return;

            var parent = _dummyPlayButton != null ? _dummyPlayButton.transform.parent : HudRoot;
            var go = new GameObject("MonsterSpawnButton", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var img = go.GetComponent<Image>();
            img.color = new Color(0.12f, 0.2f, 0.18f, 0.96f);
            img.raycastTarget = true;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(go.transform, false);
            var label = labelGo.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 15;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = new Color(0.8f, 1f, 0.85f, 1f);
            label.text = "测试怪物";
            label.raycastTarget = false;
            var labelRt = labelGo.GetComponent<RectTransform>();
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = Vector2.zero;
            labelRt.offsetMax = Vector2.zero;

            _monsterSpawnButton = go.GetComponent<Button>();
            _monsterSpawnButton.targetGraphic = img;
            _monsterSpawnButton.onClick.AddListener(ToggleMonsterSpawnPanel);

            if (_monsterSpawnOverlay == null)
            {
                var overlayGo = new GameObject("MonsterSpawnOverlay", typeof(RectTransform));
                overlayGo.transform.SetParent(transform, false);
                _monsterSpawnOverlay = overlayGo.AddComponent<MonsterSpawnOverlayView>();
                _monsterSpawnOverlay.Initialize(transform);
            }

            ApplyMonsterSpawnButtonLayout();
            go.SetActive(false);
        }

        void ToggleMonsterSpawnPanel()
        {
            if (_monsterSpawnOverlay == null)
                EnsureMonsterSpawnHud();
            if (_monsterSpawnOverlay == null)
                return;

            if (!_monsterSpawnOverlay.IsOpen)
                CloseOtherOverlays(_monsterSpawnOverlay);

            _monsterSpawnOverlay.Toggle(OnMonsterSpawnSelected);
        }

        void OnMonsterSpawnSelected(TrainingMonsterCatalog.Entry entry)
        {
            if (entry?.Template == null || _session == null)
                return;

            if (!_session.TrySpawnTrainingMonster(entry.Template, out var failReason))
            {
                if (!string.IsNullOrEmpty(failReason))
                    Debug.LogWarning("[训练场] " + failReason);
                return;
            }

            Refresh();
        }

        void OnCodexCardAddToHand(CardDefinitionSO def, int upgradeLevel)
        {
            if (def == null || _session == null)
                return;

            if (!_session.CanInteractWithBattle())
                return;

            var template = def.ToTemplate();
            var level = Math.Max(0, upgradeLevel);
            template.UpgradeLevel = level;
            CardUpgradeRules.ApplyToTemplate(template, level);
            if (_session.TryAddCardToHand(template))
                Refresh();
        }

        void OnCodexGrantRelic(RelicDefinition relic, int growthTier)
        {
            if (relic == null || _session == null)
                return;

            _session.TryGrantRelic(relic.Id, growthTier);
            Refresh();
        }

        void OnCodexGrantConsumable(ConsumableDefinition consumable)
        {
            if (consumable == null || _session == null)
                return;

            _session.TryGrantConsumable(consumable.Id);
            // 训练场从图鉴塞满时会弹出替换层；图鉴在 Tooltip 层会挡住确认/放弃
            if (!string.IsNullOrEmpty(_session.Expedition?.Run?.PendingConsumableOfferId))
                _codexOverlay?.Hide();
            Refresh();
        }

        void OnDummyPlayCardSelected(CardDefinitionSO def, int upgradeLevel)
        {
            if (def == null || _session == null)
                return;

            if (!_session.CanInteractWithBattle())
                return;

            var template = def.ToTemplate();
            var level = Math.Max(0, upgradeLevel);
            template.UpgradeLevel = level;
            CardUpgradeRules.ApplyToTemplate(template, level);
            if (_session.TryEnqueueDummyIntent(template))
                Refresh();
        }

        void EnsurePresentationSpeedHud()
        {
            if (_presentationSpeedToggle == null)
                _presentationSpeedToggle = gameObject.AddComponent<BattlePresentationSpeedToggleView>();

            _presentationSpeedToggle.EnsureCreated(HudRoot, _uiIcons);
        }

        void EnsureSettingsHud()
        {
            if (_settingsButton == null)
            {
                var go = new GameObject("BattleSettingsButton", typeof(RectTransform), typeof(Image), typeof(Button));
                go.transform.SetParent(HudRoot, false);

                var img = go.GetComponent<Image>();
                img.raycastTarget = true;
                img.preserveAspect = true;
                img.type = Image.Type.Simple;

                _settingsButton = go.GetComponent<Button>();
                _settingsButton.targetGraphic = img;
                _settingsButton.onClick.AddListener(() => _onOpenSettings?.Invoke());
                UiAudioHooks.WireButton(_settingsButton);
            }

            ApplySettingsButtonVisual();
            BattleButtonPressFeedback.Apply(_settingsButton);
            BattleUiLayoutRuntimeFix.LayoutSettingsButton(_settingsButton.transform as RectTransform);
            BattleUiLayoutRuntimeFix.PromoteHudControlOverlay(_settingsButton.transform as RectTransform);
        }

        void ApplySettingsButtonVisual()
        {
            if (_settingsButton == null)
                return;

            var img = _settingsButton.GetComponent<Image>();
            var sprite = _uiIcons != null ? _uiIcons.UiSettingButton : null;
            if (sprite != null)
            {
                img.sprite = sprite;
                img.color = Color.white;
            }
            else
            {
                img.sprite = null;
                img.color = new Color(0.14f, 0.15f, 0.2f, 0.96f);
            }
        }

        void ToggleCodexPanel()
        {
            var willOpen = _codexOverlay == null || !_codexOverlay.IsOpen;
            if (willOpen)
            {
                CloseOtherOverlays(_codexOverlay);
                _codexOverlay?.ConfigureSelection(
                    OnCodexCardAddToHand,
                    titleHint: null,
                    closeOnSelect: true,
                    showRelics: true,
                    showConsumables: true);
            }

            _codexOverlay?.RefreshCardPrefab(handPanel?.CardPrefab);
            _codexOverlay?.Toggle();
        }

        void ToggleDummyPlayPanel()
        {
            if (_codexOverlay == null)
                EnsureCodexHud();
            if (_codexOverlay == null)
                return;

            var opening = !_codexOverlay.IsOpen;
            if (opening)
                CloseOtherOverlays(_codexOverlay);

            _codexOverlay.ConfigureSelection(
                OnDummyPlayCardSelected,
                titleHint: "假人出牌 — 选择等级后按序加入意图　",
                closeOnSelect: false,
                showRelics: false,
                showConsumables: false);
            _codexOverlay.RefreshCardPrefab(handPanel?.CardPrefab);

            if (opening)
                _codexOverlay.Show();
            else
                _codexOverlay.Hide();
        }

        // 任意 UI 浮层（背包/图鉴/地图/明细）打开时，关闭其余已打开的浮层，避免叠层信息过载。
        void CloseOtherOverlays(object keepOpen)
        {
            if (!ReferenceEquals(keepOpen, _turnDetailPanel) && _turnDetailPanel != null && _turnDetailPanel.IsOpen)
                _turnDetailPanel.Hide();
            if (!ReferenceEquals(keepOpen, _codexOverlay) && _codexOverlay != null && _codexOverlay.IsOpen)
                _codexOverlay.Hide();
            if (!ReferenceEquals(keepOpen, _monsterSpawnOverlay) && _monsterSpawnOverlay != null && _monsterSpawnOverlay.IsOpen)
                _monsterSpawnOverlay.Hide();
            if (!ReferenceEquals(keepOpen, _mapPanel) && _mapPanel != null && _mapPanel.IsOpen)
                _mapPanel.Hide();
            if (!ReferenceEquals(keepOpen, _inventoryPanel) && _inventoryPanel != null && _inventoryPanel.IsOpen)
            {
                _inventoryPanel.Hide();
                ApplyInventoryBackdrop(false);
            }
        }

        void ApplyCodexButtonLayout()
        {
            if (_codexButton == null)
                return;

            BattleUiLayoutRuntimeFix.LayoutCodexButton(_codexButton.transform as RectTransform);
            ApplyFramedUtilityButton(_codexButton.GetComponent<Image>(), null, keepLabel: true);
        }

        void ApplyDummyPlayButtonLayout()
        {
            if (_dummyPlayButton == null)
                return;

            var codexRt = _codexButton != null ? _codexButton.transform as RectTransform : null;
            BattleUiLayoutRuntimeFix.LayoutDummyPlayButton(
                _dummyPlayButton.transform as RectTransform,
                codexRt);
            ApplyFramedUtilityButton(_dummyPlayButton.GetComponent<Image>(), null, keepLabel: true);
            ApplyMonsterSpawnButtonLayout();
        }

        void ApplyMonsterSpawnButtonLayout()
        {
            if (_monsterSpawnButton == null)
                return;

            BattleUiLayoutRuntimeFix.LayoutMonsterSpawnButton(
                _monsterSpawnButton.transform as RectTransform,
                _dummyPlayButton != null ? _dummyPlayButton.transform as RectTransform : null);
            ApplyFramedUtilityButton(_monsterSpawnButton.GetComponent<Image>(), null, keepLabel: true);
        }

        /// <summary>button5 外框 + 内嵌图标；无图标时仅底板（可保留 Label）。</summary>
        void ApplyFramedUtilityButton(Image frameImage, Sprite icon, bool keepLabel = false)
        {
            if (frameImage == null)
                return;

            var frame = _uiIcons != null ? _uiIcons.UiButton5 : null;
            if (frame != null)
            {
                frameImage.sprite = frame;
                frameImage.type = Image.Type.Simple;
                frameImage.preserveAspect = true;
                frameImage.color = Color.white;
            }
            else if (icon != null)
            {
                frameImage.sprite = icon;
                frameImage.type = Image.Type.Simple;
                frameImage.preserveAspect = true;
                frameImage.color = Color.white;
            }
            else
            {
                frameImage.sprite = null;
                frameImage.color = new Color(0.14f, 0.15f, 0.2f, 0.96f);
            }

            var host = frameImage.transform;
            var iconTr = host.Find("FrameIcon");
            if (icon != null && frame != null)
            {
                if (iconTr == null)
                {
                    var go = new GameObject("FrameIcon", typeof(RectTransform), typeof(Image));
                    go.transform.SetParent(host, false);
                    iconTr = go.transform;
                }

                var iconRt = iconTr as RectTransform;
                iconRt.anchorMin = new Vector2(0.18f, 0.18f);
                iconRt.anchorMax = new Vector2(0.82f, 0.82f);
                iconRt.offsetMin = Vector2.zero;
                iconRt.offsetMax = Vector2.zero;
                var iconImg = iconTr.GetComponent<Image>();
                iconImg.sprite = icon;
                iconImg.preserveAspect = true;
                iconImg.type = Image.Type.Simple;
                iconImg.color = Color.white;
                iconImg.raycastTarget = false;
                iconTr.gameObject.SetActive(true);

                if (!keepLabel)
                {
                    var label = host.Find("Label");
                    if (label != null)
                        label.gameObject.SetActive(false);
                }
            }
            else if (iconTr != null)
            {
                iconTr.gameObject.SetActive(false);
            }

            var button = frameImage.GetComponent<Button>();
            if (button != null)
                BattleButtonPressFeedback.Apply(button);
        }

        void EnsureMapHud()
        {
            if (_mapButton != null)
                return;

            var go = new GameObject("MapButton", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(HudRoot, false);

            var img = go.GetComponent<Image>();
            img.color = new Color(0.14f, 0.15f, 0.2f, 0.96f);
            img.raycastTarget = true;

            _mapButton = go.GetComponent<Button>();
            _mapButton.targetGraphic = img;
            _mapButton.onClick.AddListener(ToggleMapPanel);

            _mapPanel = gameObject.AddComponent<ExpeditionMapPanelView>();
            _mapPanel.Initialize(_session, transform, _uiIcons);
            ApplyMapButtonLayout();
        }

        void ToggleMapPanel()
        {
            var willOpen = _mapPanel == null || !_mapPanel.IsOpen;
            if (willOpen)
                CloseOtherOverlays(_mapPanel);
            _mapPanel?.Toggle();
            if (_mapPanel != null && _mapPanel.IsOpen)
                _mapPanel.Refresh();
        }

        /// <summary>快捷键 M：打开/关闭地图。</summary>
        public void ToggleMapPanelHotkey()
        {
            if (_mapButton == null || !_mapButton.gameObject.activeInHierarchy)
                return;
            ToggleMapPanel();
        }

        /// <summary>快捷键 Tab：打开/关闭背包。</summary>
        public void ToggleInventoryPanelHotkey()
        {
            if (_inventoryButton == null || !_inventoryButton.gameObject.activeInHierarchy)
                return;
            ToggleInventoryPanel();
        }

        /// <summary>快捷键 N：打开/关闭明细。</summary>
        public void ToggleTurnDetailPanelHotkey()
        {
            if (_turnLogButton == null || !_turnLogButton.gameObject.activeInHierarchy)
                return;
            ToggleTurnDetailPanel();
        }

        void ApplyMapButtonLayout()
        {
            if (_mapButton == null)
                return;

            BattleUiLayoutRuntimeFix.LayoutMapButton(_mapButton.transform as RectTransform);

            var img = _mapButton.GetComponent<Image>();
            ApplyFramedUtilityButton(img, _uiIcons != null ? _uiIcons.MapIcon : null);
            BattleUiLayoutRuntimeFix.PromoteHudControlOverlay(_mapButton.transform as RectTransform);
        }

        void EnsureExpeditionPresentation()
        {
            if (_backgroundView == null)
            {
                _backgroundView = gameObject.AddComponent<BattleBackgroundView>();
                _backgroundView.EnsureBuilt(transform, _uiIcons?.CaveBackground);
            }

            if (_postBattleOverlay == null)
            {
                _postBattleOverlay = gameObject.AddComponent<ExpeditionPostBattleOverlayView>();
                _postBattleOverlay.Initialize(
                    _session,
                    transform,
                    _uiIcons,
                    handPanel?.CardPrefab,
                    _catalog,
                    _characterVisuals,
                    _relicCatalog,
                    _consumableCatalog,
                    _definitions);
            }

            if (_shopOverlay == null)
            {
                _shopOverlay = gameObject.AddComponent<ExpeditionShopOverlayView>();
                _shopOverlay.Initialize(
                    _session,
                    transform,
                    _uiIcons,
                    handPanel?.CardPrefab,
                    _catalog,
                    _characterVisuals,
                    _relicCatalog,
                    _consumableCatalog,
                    _definitions);
            }

            EnsureExpeditionOverlays();
        }

        void EnsureExpeditionOverlays()
        {
            if (_nodeInteractOverlay == null)
            {
                _nodeInteractOverlay = gameObject.AddComponent<ExpeditionNodeInteractOverlayView>();
                _nodeInteractOverlay.Initialize(_session, transform, _uiIcons);
            }

            if (_eventSequenceOverlay == null)
            {
                _eventSequenceOverlay = gameObject.AddComponent<ExpeditionEventInteractSequenceView>();
                _eventSequenceOverlay.Initialize(
                    _session,
                    transform,
                    handPanel?.CardPrefab,
                    _catalog,
                    _characterVisuals,
                    _uiIcons,
                    _definitions);
            }
        }

        void RefreshExpeditionOverlays()
        {
            if (!_session.IsExpeditionMode)
                return;

            _nodeInteractOverlay?.Refresh();
            _eventSequenceOverlay?.Refresh();
        }

        void ApplyTurnLogButtonLayout()
        {
            if (_turnLogButton == null)
                return;

            var rt = _turnLogButton.transform as RectTransform;
            BattleUiLayoutRuntimeFix.LayoutTurnLogButton(rt);

            var img = _turnLogButton.GetComponent<Image>();
            ApplyFramedUtilityButton(img, _uiIcons != null ? _uiIcons.NoteIcon : null);
            BattleUiLayoutRuntimeFix.PromoteHudControlOverlay(rt);
        }

        void ToggleTurnDetailPanel()
        {
            var willOpen = _turnDetailPanel == null || !_turnDetailPanel.IsOpen;
            if (willOpen)
                CloseOtherOverlays(_turnDetailPanel);
            _turnDetailPanel?.Toggle();
            if (_turnDetailPanel != null && _turnDetailPanel.IsOpen)
                _turnDetailPanel.Refresh();
        }

        bool _applyingLateHudLayout;

        public void ApplyLateHudLayout()
        {
            if (_applyingLateHudLayout)
                return;

            _applyingLateHudLayout = true;
            try
            {
                EnsurePlanningEnergyHud();
                EnsureSettingsHud();
                EnsureInventoryHud();
                EnsureTurnLogHud();
                EnsureMapHud();
                if (ShouldShowBattlePlanningChrome())
                    EnsurePresentationSpeedHud();

                ApplyInventoryButtonLayout();
                ApplyTurnLogButtonLayout();
                ApplyMapButtonLayout();
                if (EnableTrainingGroundCodex || EnableBattleDevTools)
                {
                    EnsureCodexHud();
                    ApplyCodexButtonLayout();
                }

                if (EnableBattleDevTools)
                    ApplyDummyPlayButtonLayout();
                else
                    SuppressDummyMonsterTools();

                ApplySettingsButtonVisual();
                if (_settingsButton != null)
                {
                    BattleUiLayoutRuntimeFix.LayoutSettingsButton(_settingsButton.transform as RectTransform);
                    BattleUiLayoutRuntimeFix.PromoteHudControlOverlay(_settingsButton.transform as RectTransform);
                }

                BattleUiLayoutRuntimeFix.RefreshBottomHud(transform);
                if (ShouldShowBattlePlanningChrome())
                    ApplyPlanningButtonIcons();
                RefreshPlanningChromeVisibility();
            }
            finally
            {
                _applyingLateHudLayout = false;
            }
        }

        public void NotifyLayoutApplied()
        {
            handPanel?.ReapplyPoolLayout();
            _inventoryPanel?.Refresh();

            InvalidateAllEnemyHpBarLayouts();

            EnsurePlanningEnergyHud();
            BattleUiLayoutRuntimeFix.RefreshBottomHud(transform);
            if (ShouldShowBattlePlanningChrome())
                ApplyPlanningButtonIcons();
            RefreshPlanningChromeVisibility();
            _activeCardBanner?.Relayout();

            if (_session?.Engine?.State != null && ShouldShowBattlePlanningChrome())
                RefreshBattlefield(_session.Engine.State, _session.Engine.Draft);
        }

        bool _escUiSuppressed;

        public void SetEscUiSuppressed(bool suppressed)
        {
            if (_escUiSuppressed == suppressed)
                return;

            _escUiSuppressed = suppressed;
            if (!suppressed)
            {
                // 兜底：若曾误把 BattleScreen 根关掉，先恢复再 Refresh
                if (!gameObject.activeSelf)
                    gameObject.SetActive(true);
                Refresh();
                if (_session?.Engine?.State?.Phase == TurnPhase.Planning && !_session.PresentationLocked)
                    BeginPlanningIdleLoops();
                return;
            }

            RefreshPlanningChromeVisibility();
            handPanel?.gameObject.SetActive(false);
            if (_session?.Engine?.State != null)
                RefreshBattlefield(_session.Engine.State, _session.Engine.Draft);
        }

        void RefreshPlanningChromeVisibility()
        {
            var showBattleChrome = ShouldShowBattlePlanningChrome() && !_escUiSuppressed;
            var hidePlanningActions = !showBattleChrome || HasBlockingConsumableReplaceOverlay();

            var intent = enemyIntentPanel != null
                ? enemyIntentPanel.transform
                : transform.Find("HudChromeRoot/EnemyIntentPanel") ?? transform.Find("EnemyIntentPanel");
            var actions = transform.Find("HudChromeRoot/PlanningActionsRight")
                ?? transform.Find("PlanningActionsRight");
            var orderBar = transform.Find("HudChromeRoot/ActionOrderBar");
            var energyHud = HudRoot.Find("EnergyHud");
            var info = transform.Find("HudChromeRoot/PlanningInfoLeft") ?? transform.Find("PlanningInfoLeft");

            info?.gameObject.SetActive(false);
            // 旧意图灰框永不显示，避免挡住加速等按钮
            intent?.gameObject.SetActive(false);
            actions?.gameObject.SetActive(!hidePlanningActions);
            if (!showBattleChrome)
                orderBar?.gameObject.SetActive(false);
            energyHud?.gameObject.SetActive(showBattleChrome);
            selectedQueuePanel?.SetActive(false);

            if (hidePlanningActions)
            {
                targetPromptPanel?.SetActive(false);
                confirmButton?.gameObject.SetActive(false);
                skipButton?.gameObject.SetActive(false);
                if (!showBattleChrome)
                    _activeCardBanner?.Hide();
            }

            // Esc 会把图鉴/背包等 SetActive(false)；关闭后必须显式恢复，否则会永久消失。
            // 局外（选路/事件/商店等）也要能打开背包、明细、地图、设置。
            var showMetaUtility = !_escUiSuppressed;
            var showBattleOnlyUtility = showBattleChrome;

            _inventoryButton?.gameObject.SetActive(showMetaUtility);
            _mapButton?.gameObject.SetActive(showMetaUtility);
            _turnLogButton?.gameObject.SetActive(showMetaUtility);
            _settingsButton?.gameObject.SetActive(showMetaUtility);

            var inTrainingGround = _session?.Expedition?.Run?.IsTrainingGround == true;
            var showCodex = showBattleOnlyUtility
                            && (EnableBattleDevTools || (EnableTrainingGroundCodex && inTrainingGround));
            if (EnableTrainingGroundCodex || EnableBattleDevTools)
                EnsureCodexHud();

            if (showCodex)
            {
                ApplyCodexButtonLayout();
                _codexButton?.gameObject.SetActive(true);
            }
            else
            {
                _codexButton?.gameObject.SetActive(false);
                if (_codexOverlay != null && _codexOverlay.IsOpen)
                    _codexOverlay.Hide();
            }

            var showDummyPlay = EnableBattleDevTools && showBattleOnlyUtility && inTrainingGround;
            if (showDummyPlay)
            {
                ApplyDummyPlayButtonLayout();
                _dummyPlayButton?.gameObject.SetActive(true);
                _monsterSpawnButton?.gameObject.SetActive(true);
            }
            else
            {
                _dummyPlayButton?.gameObject.SetActive(false);
                _monsterSpawnButton?.gameObject.SetActive(false);
                _monsterSpawnOverlay?.Hide();
            }

            if (_presentationSpeedToggle != null)
            {
                var speedGo = HudRoot.Find("PresentationSpeedButton");
                speedGo?.gameObject.SetActive(showBattleOnlyUtility);
            }

            if (_escUiSuppressed)
            {
                handPanel?.gameObject.SetActive(false);
                // 绝不能 _actionOrderBar.gameObject.SetActive(false)：
                // ActionOrderBar 组件挂在 BattleScreen 根上，会把整棵战斗 UI 关掉导致蓝屏。
                _actionOrderBar?.SetVisible(false);
            }
        }

        bool ShouldShowBattlePlanningChrome()
        {
            if (_escUiSuppressed)
                return false;

            return ShouldShowBattleSlots();
        }

        /// <summary>消耗品替换弹层打开时，隐藏出牌/空过，避免挡住确认/放弃。</summary>
        bool HasBlockingConsumableReplaceOverlay()
        {
            if (_consumableReplaceOverlay != null && _consumableReplaceOverlay.IsOpen)
                return true;

            return !string.IsNullOrEmpty(_session?.Expedition?.Run?.PendingConsumableOfferId);
        }

        /// <summary>战场立绘/背景是否应显示（不受 ESC HUD 抑制影响）。</summary>
        bool ShouldShowBattleSlots()
        {
            if (_session == null || !_session.IsExpeditionMode)
                return true;

            return _session.Expedition.Run.Phase == ExpeditionPhase.InBattle;
        }

        void ApplyEnergyIconSprite()
        {
            if (hudEnergyIcon == null)
                return;

            var sprite = _uiIcons != null ? _uiIcons.EnergyIcon : null;
            hudEnergyIcon.sprite = sprite;
            hudEnergyIcon.type = Image.Type.Simple;
            hudEnergyIcon.enabled = true;
            hudEnergyIcon.preserveAspect = true;
            hudEnergyIcon.color = sprite != null ? Color.white : new Color(0.75f, 0.55f, 1f, 1f);
        }

        void ApplyInventoryButtonLayout()
        {
            if (_inventoryButton == null)
                return;

            var rt = _inventoryButton.transform as RectTransform;
            BattleUiLayoutRuntimeFix.LayoutInventoryButton(rt);

            var img = _inventoryButton.GetComponent<Image>();
            var icon = _uiIcons != null ? _uiIcons.InventoryIcon : null;
            ApplyFramedUtilityButton(img, icon);
            if (_inventoryFallbackLabel != null)
                _inventoryFallbackLabel.enabled = icon == null && (_uiIcons == null || _uiIcons.UiButton5 == null);
            BattleUiLayoutRuntimeFix.PromoteHudControlOverlay(rt);
        }

        void ToggleInventoryPanel()
        {
            var willOpen = _inventoryPanel == null || !_inventoryPanel.IsOpen;
            if (willOpen)
            {
                CloseOtherOverlays(_inventoryPanel);
                GameAudioService.Instance.PlayUiInventoryOpen();
            }
            else
            {
                GameAudioService.Instance.PlayUiInventoryClose();
            }

            _inventoryPanel?.Toggle();
            var open = _inventoryPanel != null && _inventoryPanel.IsOpen;
            if (open)
                _inventoryPanel.Refresh();
            ApplyInventoryBackdrop(open);
        }

        void ApplyInventoryBackdrop(bool inventoryOpen)
        {
            if (inventoryOpen)
            {
                _postBattleOverlay?.Hide();
                if (_mapPanel != null && _mapPanel.IsOpen)
                    _mapPanel.Toggle();
            }

            Refresh();
        }

        void ConfigureBattlefieldSlots()
        {
            for (var i = 0; i < playerSlots.Length && i < SlotOrder.Length; i++)
                playerSlots[i]?.Configure(SlotOrder[i], TeamSide.Player, "我方", mirror: false);
            for (var i = 0; i < enemySlots.Length && i < SlotOrder.Length; i++)
                // 玩家原画朝右、敌人原画朝左（均面向场地中央），禁止水平翻转
                enemySlots[i]?.Configure(SlotOrder[i], TeamSide.Enemy, "敌方", mirror: false);
        }

        void ConfigureKeywordTooltipRaycast()
        {
            if (keywordTooltipPanel == null)
                return;

            foreach (var graphic in keywordTooltipPanel.GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false;

            ApplyKeywordTooltipPlate();
        }

        void ApplyKeywordTooltipPlate()
        {
            if (keywordTooltipPanel == null)
                return;

            var img = keywordTooltipPanel.GetComponent<Image>();
            if (img == null)
                img = keywordTooltipPanel.AddComponent<Image>();

            var plate = _uiIcons != null ? _uiIcons.UiInformationPlate : null;
            if (plate != null)
            {
                img.sprite = plate;
                img.type = Image.Type.Simple;
                img.preserveAspect = false;
                img.color = Color.white;
            }

            foreach (var fx in keywordTooltipPanel.GetComponents<Outline>())
                Destroy(fx);
            img.raycastTarget = false;
        }

        public void Refresh()
        {
            if (_session == null)
                return;

            if (_session.Engine?.State != null)
            {
                var state = _session.Engine.State;
                var draft = _session.Engine.Draft;
                var expeditionBlocks = _session.ExpeditionBlocksInput;

                RefreshHud(state);
                RefreshBattlefield(state, draft);
                RefreshActionTimeline(state, draft);
                RefreshTargetPrompt(state, draft);
                RefreshTargetCancelBackdrop(draft);
                RefreshActions(state, expeditionBlocks);
                RefreshFelskullChoice(state);
                RefreshPsionicScry(state);
            }
            else
            {
                // 选路线等非战斗阶段 Engine 为空：必须关掉战场立绘，否则会残留上一场战斗的槽位
                SetBattlefieldVisible(false);
                ClearCombatantHoverDetails();
                RefreshPlanningChromeVisibility();
            }

            RefreshHand(_session.Engine?.State);
            if (_berserkerPanel == null && HandCardPrefab != null)
            {
                _berserkerPanel = gameObject.AddComponent<BerserkerBattlePanel>();
                _berserkerPanel.Initialize(_session, HandCardPrefab, _catalog, _characterVisuals, _uiIcons, _definitions);
            }
            _berserkerPanel?.Refresh();

            RefreshExpeditionOverlay();
            RefreshExpeditionPresentation();
            _inventoryPanel?.Refresh();
            _consumableReplaceOverlay?.Refresh();
            _turnDetailPanel?.Refresh();
            if (_session.IsExpeditionMode && !(_inventoryPanel?.IsOpen ?? false))
            {
                _mapPanel?.Refresh();
                RefreshExpeditionOverlays();
                _shopOverlay?.Refresh();
            }

            _cardDeckReplaceOverlay?.Refresh();
            _cardPackPickOverlay?.Refresh();
            _altarOverlay?.Refresh();

            RefreshPlanningChromeVisibility();
            EnsureTutorialCoach();
            TutorialCoachDriver.TryShow(_session, this, _tutorialCoach);

            if (_session.Engine?.State != null
                && ShouldShowBattlePlanningChrome()
                && _session.Engine.State.Phase == TurnPhase.Planning
                && !_session.PresentationLocked)
            {
                BeginPlanningIdleLoops();
            }
        }

        void RefreshHud(BattleState state)
        {
            ResolveHudReferences();

            var showBattleChrome = ShouldShowBattlePlanningChrome();
            var energyHud = HudRoot.Find("EnergyHud");
            energyHud?.gameObject.SetActive(showBattleChrome);

            if (!showBattleChrome)
                return;

            ApplyEnergyIconSprite();
            if (hudEnergyIcon != null)
                FixEnergyIconLayout(hudEnergyIcon);

            if (energyValueText != null)
            {
                energyValueText.gameObject.SetActive(true);
                energyValueText.text = $"{state.EnergyCurrent}/{state.EnergyMax}";
                energyValueText.color = Color.white;
            }

            var energyRow = hudEnergyIcon != null ? hudEnergyIcon.transform.parent as RectTransform : null;
            if (energyRow != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(energyRow);

            if (_inventoryButton != null)
                ApplyInventoryButtonLayout();

            if (titleText != null)
                titleText.gameObject.SetActive(false);

            if (subtitleText != null)
                subtitleText.gameObject.SetActive(false);
        }

        void RefreshBattlefield(BattleState state, PlanningDraft draft)
        {
            // ESC 只隐藏 HUD，不隐藏立绘槽；否则关菜单后会出现空战场/蓝屏感
            if (!ShouldShowBattleSlots())
            {
                SetBattlefieldVisible(false);
                ClearCombatantHoverDetails();
                return;
            }

            SetBattlefieldVisible(true);

            var awaitingCard = draft.AwaitingTargetCardId;
            var awaitingConsumable = draft.IsAwaitingConsumableTarget;
            CardInstanceState awaitingCardState = null;
            CombatantState owner = null;
            List<CombatantState> validTargets = null;

            if (awaitingCard != null)
            {
                awaitingCardState = state.GetCard(awaitingCard.Value);
                if (awaitingCardState != null)
                {
                    var ownerId = PositionRules.GetOwnerCombatantId(state, awaitingCardState);
                    owner = ownerId != null ? state.GetCombatant(ownerId) : null;
                    validTargets = CardRules.GetValidTargetCandidates(state, awaitingCardState, owner);
                }
            }
            else if (awaitingConsumable &&
                     ConsumableDatabase.TryGet(draft.AwaitingConsumableId, out var consumableDef))
            {
                validTargets = ConsumableRules.GetValidTargets(state, consumableDef);
            }

            var targetMode = awaitingCardState != null || awaitingConsumable;
            if (!targetMode)
                ClearDamagePreviewTarget(silent: true);

            RefreshSlotRow(enemySlots, state, targetMode, validTargets, _session.PresentationSnapshot, showExpBar: false);
            // 战斗信息框只显示等级/生命/速度等，不显示经验
            RefreshSlotRow(playerSlots, state, targetMode, validTargets, _session.PresentationSnapshot,
                showExpBar: false);
            EnsureEnemyHpBarAlignment();
        }

        void EnsureEnemyHpBarAlignment()
        {
            if (playerSlots == null || enemySlots == null)
                return;

            float? referenceY = null;
            float? referenceFeetY = null;
            if (playerSlots.Length > 1 && playerSlots[1] != null
                && !string.IsNullOrEmpty(playerSlots[1].CombatantId))
            {
                referenceY = playerSlots[1].GetHpBarWorldY();
                referenceFeetY = playerSlots[1].GetFeetWorldPosition().y;
            }
            else
            {
                foreach (var slot in playerSlots)
                {
                    if (slot == null || string.IsNullOrEmpty(slot.CombatantId))
                        continue;

                    referenceY = slot.GetHpBarWorldY();
                    referenceFeetY = slot.GetFeetWorldPosition().y;
                    break;
                }
            }

            if (!referenceY.HasValue)
                return;

            foreach (var slot in enemySlots)
                slot?.EnsureFixedEnemyHpBarLayout(referenceY.Value,referenceFeetY);
        }

        public void SyncCombatantSlotLayout(string combatantId)
        {
            if (string.IsNullOrEmpty(combatantId))
                return;

            foreach (var slot in enemySlots)
            {
                if (slot != null && slot.CombatantId == combatantId)
                    slot.SyncEnemyLayoutAfterPresentation();
            }
        }

        public void InvalidateAllEnemyHpBarLayouts()
        {
            if (enemySlots == null)
                return;

            foreach (var slot in enemySlots)
                slot?.InvalidateEnemyHpBarLayout();
        }

        void RefreshSlotRow(
            CombatantSlotView[] slots,
            BattleState state,
            bool targetMode,
            List<CombatantState> validTargets,
            PresentationSnapshot presentation,
            bool showExpBar)
        {
            if (slots == null)
                return;

            foreach (var slot in slots)
                slot?.Refresh(state, targetMode, validTargets, _characterVisuals, _uiIcons, presentation, showExpBar, _session);
        }

        void ClearCombatantHoverDetails()
        {
            ClearSlotRowHoverDetails(enemySlots);
            ClearSlotRowHoverDetails(playerSlots);
        }

        void ClearSlotRowHoverDetails(CombatantSlotView[] slots)
        {
            if (slots == null)
                return;

            foreach (var slot in slots)
                slot?.DismissHoverDetail();
        }

        void RefreshActionTimeline(BattleState state, PlanningDraft draft)
        {
            selectedQueuePanel?.SetActive(false);
            RefreshActionOrderBar(state, draft);

            // 旧右下意图面板已废弃；永久关闭以免灰框挡 UI
            if (enemyIntentPanel != null)
                enemyIntentPanel.SetActive(false);
            var legacyIntent = transform.Find("HudChromeRoot/EnemyIntentPanel") ?? transform.Find("EnemyIntentPanel");
            legacyIntent?.gameObject.SetActive(false);
        }

        void RefreshActionOrderBar(BattleState state, PlanningDraft draft)
        {
            EnsureActionOrderBar();
            if (_actionOrderBar == null)
                return;

            if (!ShouldShowBattlePlanningChrome())
            {
                _actionOrderBar.SetVisible(false);
                return;
            }

            var presenting = _session.PresentationLocked
                && _session.PresentationSnapshot?.HasTurnPresentation == true;
            var planning = state.Phase == TurnPhase.Planning;
            if (!planning && !presenting)
            {
                _actionOrderBar.SetVisible(false);
                return;
            }

            List<ActionOrderVisualEntry> entries;
            if (presenting)
            {
                entries = BattleUiFormatters.BuildActionOrderVisualEntriesFromSnapshot(
                    state, _session.PresentationSnapshot);
            }
            else
            {
                _actionOrderBar.ClearProgress();
                var hasPlayerCards = draft != null && draft.SelectedQueue.Count > 0;
                var steps = _session.Engine.PreviewResolutionSteps();
                entries = BattleUiFormatters.BuildActionOrderVisualEntries(state, draft, steps);
                if (!hasPlayerCards && (entries == null || entries.Count == 0))
                {
                    entries = BattleUiFormatters.BuildActionOrderVisualEntriesFromEnemyIntents(state);
                }

                entries = BuildOrderPreviewWithHoveredCard(state, draft) ?? entries;
            }

            var hasEntries = entries != null && entries.Count > 0;
            _actionOrderBar.SetVisible(hasEntries);
            if (hasEntries)
                _actionOrderBar.RefreshEntries(entries);
        }

        /// <summary>悬停一张可选的手牌时，在行动条里预演它会插到哪个位置。</summary>
        List<ActionOrderVisualEntry> BuildOrderPreviewWithHoveredCard(BattleState state, PlanningDraft draft)
        {
            if (_orderPreviewCardId <= 0 || draft == null || !_session.CanInteractWithBattle()
                || draft.IsSelected(_orderPreviewCardId)
                || draft.AwaitingTargetCardId.HasValue && draft.AwaitingTargetCardId != _orderPreviewCardId
                || !draft.IsCardSelectable(_orderPreviewCardId) && draft.AwaitingTargetCardId != _orderPreviewCardId)
                return null;

            var card = state.GetCard(_orderPreviewCardId);
            if (card == null || card.Keywords.Contains("quick_start") || !state.PlayerHand.Contains(card))
                return null;

            var steps = _session.Engine.PreviewResolutionStepsWith(_orderPreviewCardId);
            var entries = BattleUiFormatters.BuildActionOrderVisualEntries(state, draft, steps);
            for (var i = 0; i < entries.Count; i++)
            {
                if (entries[i].Card?.InstanceId != _orderPreviewCardId)
                    continue;

                var entry = entries[i];
                entry.IsGhost = true;
                entries[i] = entry;
            }

            return entries;
        }

        void HandleHandCardHoverEnter(CardInstanceState card, RectTransform anchor)
        {
            ShowHandKeywordTooltip(card, anchor);
            SetOrderPreviewCard(card?.InstanceId ?? 0);
            HighlightCardOwner(card);
        }

        void HighlightCardOwner(CardInstanceState card)
        {
            var state = _session?.Engine?.State;
            var ownerId = state != null && card != null
                ? Grimhand.Battle.Rules.PositionRules.GetOwnerCombatantId(state, card)
                : null;
            foreach (var slot in playerSlots)
                slot?.SetOwnerHighlight(ownerId != null && slot.CombatantId == ownerId);
        }

        void HandleHandCardHoverExit()
        {
            HideKeywordTooltip();
            SetOrderPreviewCard(0);
            HighlightCardOwner(null);
        }

        void SetOrderPreviewCard(int cardInstanceId)
        {
            if (_orderPreviewCardId == cardInstanceId)
                return;

            _orderPreviewCardId = cardInstanceId;
            var state = _session?.Engine?.State;
            if (state != null && state.Phase == TurnPhase.Planning && !_session.PresentationLocked)
                RefreshActionOrderBar(state, _session.Engine.Draft);
        }

        void RefreshSelectedQueue(BattleState state, PlanningDraft draft)
        {
            selectedQueuePanel?.SetActive(false);
        }

        void EnsureTargetPromptPresentation()
        {
            if (targetPromptPanel == null)
                return;

            var rt = targetPromptPanel.GetComponent<RectTransform>();
            if (rt != null)
            {
                // 快进按钮左下：与 PresentationSpeedButton（右上 12px / 96px）对齐
                const float speedGap = 12f;
                const float speedSize = 96f;
                rt.anchorMin = new Vector2(1f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 1f);
                rt.anchoredPosition = new Vector2(-(speedGap + 8f), -(speedGap + speedSize + 8f));
                rt.sizeDelta = new Vector2(UiInfoPlateMetrics.MinWidth + 40f, 88f);
            }

            var img = targetPromptPanel.GetComponent<Image>();
            if (img == null)
                img = targetPromptPanel.AddComponent<Image>();

            var plate = _uiIcons != null ? _uiIcons.UiInformationPlate : null;
            if (plate != null)
            {
                img.sprite = plate;
                img.type = Image.Type.Simple;
                img.preserveAspect = false;
                img.color = Color.white;
            }
            else
            {
                img.sprite = null;
                img.color = new Color(0.08f, 0.08f, 0.1f, 0.92f);
            }

            img.raycastTarget = false;
            foreach (var fx in targetPromptPanel.GetComponents<Outline>())
                Destroy(fx);

            if (targetPromptText == null)
                return;

            targetPromptText.alignment = TextAnchor.MiddleCenter;
            targetPromptText.fontStyle = FontStyle.Bold;
            targetPromptText.fontSize = Mathf.Max(targetPromptText.fontSize, 22);
            targetPromptText.color = new Color(0.96f, 0.93f, 0.86f, 1f);
            targetPromptText.horizontalOverflow = HorizontalWrapMode.Wrap;
            targetPromptText.verticalOverflow = VerticalWrapMode.Overflow;
            targetPromptText.raycastTarget = false;
            UiInfoPlateMetrics.ApplyTextInsets(targetPromptText.rectTransform);
        }

        void RefreshTargetPrompt(BattleState state, PlanningDraft draft)
        {
            if (targetPromptPanel == null)
                return;

            if (!ShouldShowBattlePlanningChrome())
            {
                targetPromptPanel.SetActive(false);
                return;
            }

            var awaiting = draft.AwaitingTargetCardId;
            var awaitingConsumable = draft.IsAwaitingConsumableTarget;
            var show = state.Phase == TurnPhase.Planning && (awaiting != null || awaitingConsumable);
            targetPromptPanel.SetActive(show);
            if (!show || targetPromptText == null)
                return;

            if (awaitingConsumable &&
                ConsumableDatabase.TryGet(draft.AwaitingConsumableId, out var consumableDef))
            {
                targetPromptText.text = consumableDef.TargetKind switch
                {
                    ConsumableTargetKind.SingleAlly => "选择一名友军",
                    ConsumableTargetKind.SingleEnemy => "选择一名敌军",
                    _ => "选择一名目标"
                };
                FitTargetPromptPlate();
                return;
            }

            var card = state.GetCard(awaiting.Value);
            if (card == null)
            {
                targetPromptText.text = "选择一名目标";
                FitTargetPromptPlate();
                return;
            }

            var side = CardRules.GetRequiredTargetPick(card);
            targetPromptText.text = side switch
            {
                TargetPickSide.Ally => "选择一名友军",
                TargetPickSide.Enemy => "选择一名敌军",
                _ => "选择一名目标"
            };
            FitTargetPromptPlate();
        }

        void FitTargetPromptPlate()
        {
            if (targetPromptPanel == null || targetPromptText == null)
                return;

            var rt = targetPromptPanel.GetComponent<RectTransform>();
            if (rt == null)
                return;

            var panelW = UiInfoPlateMetrics.MinWidth + 40f;
            var innerW = UiInfoPlateMetrics.InnerWidth(panelW);
            var h = UiInfoPlateMetrics.MeasureHeight(targetPromptText, targetPromptText.text, innerW);
            rt.sizeDelta = UiInfoPlateMetrics.FitPanelSize(innerW, h);
            UiInfoPlateMetrics.ApplyTextInsets(targetPromptText.rectTransform);
        }

        void RefreshTargetCancelBackdrop(PlanningDraft draft)
        {
            var show = ShouldShowBattlePlanningChrome()
                && draft != null
                && (draft.AwaitingTargetCardId != null || draft.IsAwaitingConsumableTarget);

            if (!show)
            {
                if (_targetCancelBackdrop != null)
                    _targetCancelBackdrop.gameObject.SetActive(false);
                return;
            }

            EnsureTargetCancelBackdrop();
            _targetCancelBackdrop.gameObject.SetActive(true);
            _targetCancelBackdrop.transform.SetAsFirstSibling();
        }

        void EnsureTargetCancelBackdrop()
        {
            if (_targetCancelBackdrop != null)
                return;

            var go = new GameObject("TargetCancelBackdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.color = new Color(0f, 0f, 0f, 0.01f);
            img.raycastTarget = true;
            _targetCancelBackdrop = go.GetComponent<Button>();
            _targetCancelBackdrop.onClick.AddListener(() =>
            {
                _session?.CancelTargetSelection();
                Refresh();
            });
            go.SetActive(false);
        }

        void OnDamagePreviewEnter(CombatantState unit)
        {
            if (unit == null || string.IsNullOrEmpty(unit.Id))
                return;

            var draft = _session?.Engine?.Draft;
            if (draft?.AwaitingTargetCardId == null)
                return;

            if (_damagePreviewCombatantId == unit.Id)
                return;

            _damagePreviewCombatantId = unit.Id;
            RefreshHand(_session?.Engine?.State);
        }

        void OnDamagePreviewExit() => ClearDamagePreviewTarget();

        void ClearDamagePreviewTarget(bool silent = false)
        {
            if (string.IsNullOrEmpty(_damagePreviewCombatantId))
                return;

            _damagePreviewCombatantId = null;
            if (!silent)
                RefreshHand(_session?.Engine?.State);
        }

        void RefreshHand(BattleState state)
        {
            if (handPanel == null)
                return;

            var showHand = state != null
                           && ShouldShowBattlePlanningChrome()
                           && !state.AwaitingPsionicScry;
            handPanel.gameObject.SetActive(showHand);
            if (!showHand)
                return;

            CombatantState damagePreviewTarget = null;
            if (!string.IsNullOrEmpty(_damagePreviewCombatantId))
                damagePreviewTarget = state.GetCombatant(_damagePreviewCombatantId);

            handPanel.Refresh(
                state,
                _session,
                _catalog,
                _uiIcons,
                _characterVisuals,
                _definitions,
                id =>
                {
                    ClearDamagePreviewTarget(silent: true);
                    _session.ToggleCard(id);
                    Refresh();
                },
                id =>
                {
                    ClearDamagePreviewTarget(silent: true);
                    _session.TryQuickStartCard(id);
                    Refresh();
                },
                HandleHandCardHoverEnter,
                HandleHandCardHoverExit,
                damagePreviewTarget);
        }

        void RefreshActions(BattleState state, bool expeditionBlocks)
        {
            var actionsRoot = transform.Find("HudChromeRoot/PlanningActionsRight")
                ?? transform.Find("PlanningActionsRight");

            if (!ShouldShowBattlePlanningChrome()
                || HasBlockingConsumableReplaceOverlay())
            {
                actionsRoot?.gameObject.SetActive(false);
                confirmButton?.gameObject.SetActive(false);
                skipButton?.gameObject.SetActive(false);
                return;
            }

            var planning = state.Phase == TurnPhase.Planning
                && !expeditionBlocks
                && !(_presentationBusy?.Invoke() ?? false);

            if (actionsRoot != null)
                actionsRoot.gameObject.SetActive(true);

            if (confirmButton != null)
            {
                confirmButton.gameObject.SetActive(true);
                confirmButton.interactable = planning && _session.Engine.Draft.SelectedQueue.Count > 0;
            }

            if (skipButton != null)
            {
                skipButton.gameObject.SetActive(true);
                skipButton.interactable = planning;
            }

            ApplyPlanningButtonIcons();
        }

        void SetBattlefieldVisible(bool visible)
        {
            foreach (var slot in playerSlots)
            {
                if (slot != null)
                    slot.gameObject.SetActive(visible);
            }

            foreach (var slot in enemySlots)
            {
                if (slot != null)
                    slot.gameObject.SetActive(visible);
            }
        }

        /// <summary>离开战斗 / 非战斗阶段强制隐藏立绘槽。</summary>
        public void HideBattlefieldSlots()
        {
            SetBattlefieldVisible(false);
            ClearCombatantHoverDetails();
        }

        /// <summary>返回营地前关掉所有远征内浮层（背包/地图/图鉴/战后等），避免卡在背包界面。</summary>
        public void ForceCloseAllExpeditionOverlays()
        {
            if (_inventoryPanel != null && _inventoryPanel.IsOpen)
            {
                _inventoryPanel.Hide();
                ApplyInventoryBackdrop(false);
            }

            if (_mapPanel != null && _mapPanel.IsOpen)
                _mapPanel.Hide();
            if (_codexOverlay != null && _codexOverlay.IsOpen)
                _codexOverlay.Hide();
            if (_turnDetailPanel != null && _turnDetailPanel.IsOpen)
                _turnDetailPanel.Hide();
            if (_monsterSpawnOverlay != null && _monsterSpawnOverlay.IsOpen)
                _monsterSpawnOverlay.Hide();

            _altarOverlay?.Refresh();
            _postBattleOverlay?.Hide();
            if (runEndPanel != null)
                runEndPanel.SetActive(false);
            if (expeditionOverlay != null)
                expeditionOverlay.SetActive(false);

            ClearCombatantHoverDetails();
            HideKeywordTooltip();
            SetEscUiSuppressed(false);
        }

        /// <summary>ESC 逐级关闭局内浮层；无浮层时返回 false。</summary>
        public bool TryHandleEscapeOverlays()
        {
            if (_tutorialCoach != null && _tutorialCoach.TryDismissViaEscape())
                return true;

            // 祭坛子界面返回/取消；一级 Hub 不消费，继续打开 ESC 菜单
            if (_altarOverlay != null && _altarOverlay.TryHandleEscape())
                return true;

            if (_inventoryPanel != null && _inventoryPanel.IsOpen)
            {
                if (_inventoryPanel.TryHandleEscape())
                {
                    if (!_inventoryPanel.IsOpen)
                        ApplyInventoryBackdrop(false);
                    return true;
                }
            }

            if (_mapPanel != null && _mapPanel.IsOpen)
            {
                _mapPanel.Hide();
                return true;
            }

            if (_codexOverlay != null && _codexOverlay.IsOpen)
            {
                _codexOverlay.Hide();
                return true;
            }

            if (_turnDetailPanel != null && _turnDetailPanel.IsOpen)
            {
                _turnDetailPanel.Hide();
                return true;
            }

            if (_monsterSpawnOverlay != null && _monsterSpawnOverlay.IsOpen)
            {
                _monsterSpawnOverlay.Hide();
                return true;
            }

            return false;
        }

        void RefreshExpeditionPresentation()
        {
            var expedition = _session.IsExpeditionMode;
            var training = _session.Expedition?.Run?.IsTrainingGround == true;
            var layer = Mathf.Max(
                ExpeditionPathArt.ResolvePresentationLayer(_session.Expedition?.Run),
                _session.Expedition?.Run?.MapStartLayer ?? 1);
            var phase = _session.Expedition?.Run?.Phase;
            var bg = training
                ? _uiIcons?.TrainingGroundBackground
                : phase == ExpeditionPhase.RouteSelect
                    ? ExpeditionPathArt.ResolveRouteSelectBackground(_uiIcons, layer)
                    : ExpeditionPathArt.ResolveBackground(_uiIcons, layer);
            var bgAlpha = phase == ExpeditionPhase.RouteSelect ? 1f : 0.88f;
            _backgroundView?.EnsureBuilt(transform, bg ?? _uiIcons?.CaveBackground, bgAlpha);
            _backgroundView?.SetVisible(expedition);
            UpdateExpeditionAudio(expedition, layer);

            if (_postBattleOverlay == null)
                return;

            if (_inventoryPanel != null && _inventoryPanel.IsOpen)
            {
                _postBattleOverlay.Hide();
                return;
            }

            if (_presentationBusy?.Invoke() == true)
            {
                _postBattleOverlay.Hide();
                return;
            }

            _postBattleOverlay.Refresh();
            // 奖励/选路遮罩出现时清掉战斗悬停信息框，避免残留
            if (_session.Expedition?.Run?.Phase is ExpeditionPhase.RewardPickup
                or ExpeditionPhase.RouteSelect)
            {
                HideKeywordTooltip();
                ClearCombatantHoverDetails();
            }
        }

        void UpdateExpeditionAudio(bool expedition, int layer)
        {
            var audio = GameAudioService.Instance;
            var inBattle = expedition
                           && _session.Expedition?.Run != null
                           && _session.Expedition.Run.Phase == ExpeditionPhase.InBattle;
            var sandboxBattle = !expedition && _session.Engine?.State != null;

            if (!expedition)
            {
                if (sandboxBattle)
                {
                    if (!_battleBgmActive)
                        audio.PlayBattleBgm(reselect: true);
                    else
                        audio.PlayBattleBgm(reselect: false);
                    _battleBgmActive = true;
                }
                else
                {
                    _battleBgmActive = false;
                }

                return;
            }

            if (inBattle)
            {
                if (!_battleBgmActive)
                {
                    audio.PlayBattleBgm(reselect: true);
                    if (Grimhand.Expedition.ExpeditionRegionRules.IsMandatoryBossLayer(layer))
                        audio.PlayBattleBossIntro();
                }
                else
                    audio.PlayBattleBgm(reselect: false);
                _battleBgmActive = true;
            }
            else
            {
                _battleBgmActive = false;
                audio.PlayMapBgm(Mathf.Max(1, layer));
            }
        }

        void RefreshExpeditionOverlay()
        {
            if (!_session.IsExpeditionMode)
            {
                expeditionOverlay?.SetActive(false);
                return;
            }

            var phase = _session.Expedition.Run.Phase;
            var showRunEnd = phase is ExpeditionPhase.RunComplete or ExpeditionPhase.RunFailed;
            var presentationBusy = _presentationBusy?.Invoke() ?? false;

            if (expeditionOverlay != null)
            {
                expeditionOverlay.SetActive(showRunEnd && !presentationBusy);
                if (showRunEnd && !presentationBusy)
                {
                    routeSelectPanel?.SetActive(false);
                    runEndPanel?.SetActive(true);
                    EnsureRunEndChrome();

                    if (phase == ExpeditionPhase.RunComplete)
                    {
                        var run = _session.Expedition.Run;
                        runEndTitleText.text = "远征胜利";
                        if (runEndBodyText != null)
                        {
                            runEndBodyText.text = "";
                            runEndBodyText.gameObject.SetActive(false);
                        }

                        SetRunEndStatsVisible(true);
                        SetRunEndStatValues(run.TotalXpGained, run.TotalGoldGained);
                        SetRunEndButtonLabel("返回营地");
                    }
                    else if (phase == ExpeditionPhase.RunFailed)
                    {
                        var run = _session.Expedition.Run;
                        var abandoned = !string.IsNullOrEmpty(run.LastEventMessage)
                            && run.LastEventMessage.Contains("放弃");
                        runEndTitleText.text = abandoned ? "远征结束" : "远征失败";
                        if (runEndBodyText != null)
                        {
                            // 放弃：不展示额外说明；战败：保留失败原因
                            if (abandoned)
                            {
                                runEndBodyText.text = "";
                                runEndBodyText.gameObject.SetActive(false);
                            }
                            else
                            {
                                runEndBodyText.gameObject.SetActive(true);
                                runEndBodyText.text = string.IsNullOrEmpty(run.LastEventMessage)
                                    ? "队伍已无法继续作战。"
                                    : run.LastEventMessage;
                            }
                        }

                        SetRunEndStatsVisible(true);
                        SetRunEndStatValues(run.TotalXpGained, run.TotalGoldGained);
                        SetRunEndButtonLabel("返回营地");
                    }
                }
            }
        }

        void EnsureRunEndChrome()
        {
            if (runEndPanel == null)
                return;

            var panelRt = runEndPanel.transform as RectTransform;
            if (panelRt != null)
            {
                // event_plate 约 1203×1308
                const float width = 620f;
                const float aspect = 1203f / 1308f;
                panelRt.sizeDelta = new Vector2(width, width / aspect);
            }

            var panelImage = runEndPanel.GetComponent<Image>();
            if (panelImage != null)
            {
                var plate = _uiIcons != null ? _uiIcons.UiEventPlate : null;
                if (plate != null)
                {
                    panelImage.sprite = plate;
                    panelImage.type = Image.Type.Simple;
                    panelImage.preserveAspect = false;
                    panelImage.color = Color.white;
                }
            }

            if (runEndTitleText != null)
            {
                var titleRt = runEndTitleText.rectTransform;
                titleRt.anchorMin = new Vector2(0.08f, 0.72f);
                titleRt.anchorMax = new Vector2(0.92f, 0.88f);
                titleRt.offsetMin = Vector2.zero;
                titleRt.offsetMax = Vector2.zero;
                runEndTitleText.alignment = TextAnchor.MiddleCenter;
                runEndTitleText.fontSize = 36;
                runEndTitleText.fontStyle = FontStyle.Bold;
                runEndTitleText.color = new Color(0.96f, 0.92f, 0.78f, 1f);
            }

            if (runEndBodyText != null)
            {
                var bodyRt = runEndBodyText.rectTransform;
                bodyRt.anchorMin = new Vector2(0.1f, 0.42f);
                bodyRt.anchorMax = new Vector2(0.9f, 0.68f);
                bodyRt.offsetMin = Vector2.zero;
                bodyRt.offsetMax = Vector2.zero;
                runEndBodyText.alignment = TextAnchor.MiddleCenter;
                runEndBodyText.fontSize = 20;
                runEndBodyText.color = new Color(0.90f, 0.86f, 0.78f, 1f);
            }

            EnsureRunEndStatsRow();

            if (runRestartButton != null)
            {
                const float buttonWidth = 300f;
                const float button6Aspect = 512f / 216f;
                var btnRt = runRestartButton.transform as RectTransform;
                if (btnRt != null)
                {
                    btnRt.anchorMin = new Vector2(0.5f, 0.08f);
                    btnRt.anchorMax = new Vector2(0.5f, 0.08f);
                    btnRt.pivot = new Vector2(0.5f, 0f);
                    btnRt.anchoredPosition = Vector2.zero;
                    btnRt.sizeDelta = new Vector2(buttonWidth, buttonWidth / button6Aspect);
                }

                var plate = _uiIcons != null ? _uiIcons.UiButton6 : null;
                var bg = runRestartButton.GetComponent<Image>();
                if (bg != null)
                {
                    bg.sprite = plate;
                    bg.type = Image.Type.Simple;
                    bg.preserveAspect = false;
                    bg.color = plate != null ? Color.white : new Color(0.24f, 0.26f, 0.32f, 1f);
                }

                runRestartButton.targetGraphic = bg;
                runRestartButton.transition = Selectable.Transition.None;

                var label = runRestartButton.GetComponentInChildren<Text>();
                if (label != null)
                {
                    label.fontSize = 24;
                    label.fontStyle = FontStyle.Bold;
                    label.alignment = TextAnchor.MiddleCenter;
                    label.color = new Color(0.96f, 0.92f, 0.78f, 1f);
                    var labelRt = label.rectTransform;
                    labelRt.anchorMin = Vector2.zero;
                    labelRt.anchorMax = Vector2.one;
                    labelRt.offsetMin = new Vector2(16f, 8f);
                    labelRt.offsetMax = new Vector2(-16f, -12f);
                }
            }
        }

        void EnsureRunEndStatsRow()
        {
            if (runEndPanel == null)
                return;

            if (_runEndStatsRow == null)
            {
                var existing = runEndPanel.transform.Find("RunEndStatsRow");
                if (existing != null)
                    _runEndStatsRow = existing as RectTransform;
            }

            if (_runEndStatsRow == null)
            {
                var go = new GameObject("RunEndStatsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
                go.transform.SetParent(runEndPanel.transform, false);
                _runEndStatsRow = go.GetComponent<RectTransform>();
                var layout = go.GetComponent<HorizontalLayoutGroup>();
                layout.spacing = 48f;
                layout.childAlignment = TextAnchor.MiddleCenter;
                layout.childControlWidth = false;
                layout.childControlHeight = false;
                layout.childForceExpandWidth = false;
                layout.childForceExpandHeight = false;

                CreateRunEndStatItem(_runEndStatsRow, "XpStat", out _runEndXpIcon, out _runEndXpValueText);
                CreateRunEndStatItem(_runEndStatsRow, "GoldStat", out _runEndGoldIcon, out _runEndGoldValueText);
            }
            else
            {
                if (_runEndXpIcon == null || _runEndXpValueText == null)
                {
                    var xp = _runEndStatsRow.Find("XpStat");
                    if (xp != null)
                    {
                        _runEndXpIcon = xp.Find("Icon")?.GetComponent<Image>();
                        _runEndXpValueText = xp.Find("Value")?.GetComponent<Text>();
                    }
                }

                if (_runEndGoldIcon == null || _runEndGoldValueText == null)
                {
                    var gold = _runEndStatsRow.Find("GoldStat");
                    if (gold != null)
                    {
                        _runEndGoldIcon = gold.Find("Icon")?.GetComponent<Image>();
                        _runEndGoldValueText = gold.Find("Value")?.GetComponent<Text>();
                    }
                }
            }

            _runEndStatsRow.anchorMin = new Vector2(0.12f, 0.36f);
            _runEndStatsRow.anchorMax = new Vector2(0.88f, 0.58f);
            _runEndStatsRow.offsetMin = Vector2.zero;
            _runEndStatsRow.offsetMax = Vector2.zero;

            if (_runEndXpIcon != null)
            {
                _runEndXpIcon.sprite = _uiIcons != null ? _uiIcons.XpIcon : null;
                _runEndXpIcon.enabled = _runEndXpIcon.sprite != null;
                _runEndXpIcon.color = Color.white;
                _runEndXpIcon.preserveAspect = true;
            }

            if (_runEndGoldIcon != null)
            {
                _runEndGoldIcon.sprite = _uiIcons != null ? _uiIcons.GoldIcon : null;
                _runEndGoldIcon.enabled = _runEndGoldIcon.sprite != null;
                _runEndGoldIcon.color = Color.white;
                _runEndGoldIcon.preserveAspect = true;
            }
        }

        static void CreateRunEndStatItem(
            Transform parent,
            string name,
            out Image icon,
            out Text value)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(180f, 56f);
            var layout = go.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(go.transform, false);
            var iconRt = iconGo.GetComponent<RectTransform>();
            iconRt.sizeDelta = new Vector2(48f, 48f);
            icon = iconGo.GetComponent<Image>();
            icon.raycastTarget = false;

            var valueGo = new GameObject("Value", typeof(RectTransform), typeof(Text));
            valueGo.transform.SetParent(go.transform, false);
            var valueRt = valueGo.GetComponent<RectTransform>();
            valueRt.sizeDelta = new Vector2(110f, 48f);
            value = valueGo.GetComponent<Text>();
            value.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            value.fontSize = 28;
            value.fontStyle = FontStyle.Bold;
            value.alignment = TextAnchor.MiddleLeft;
            value.color = new Color(0.96f, 0.92f, 0.78f, 1f);
            value.raycastTarget = false;
            value.text = "0";
        }

        void SetRunEndStatsVisible(bool visible)
        {
            if (_runEndStatsRow != null)
                _runEndStatsRow.gameObject.SetActive(visible);
        }

        void SetRunEndStatValues(int xp, int gold)
        {
            if (_runEndXpValueText != null)
                _runEndXpValueText.text = xp.ToString();
            if (_runEndGoldValueText != null)
                _runEndGoldValueText.text = gold.ToString();
        }

        void SetRunEndButtonLabel(string label)
        {
            if (runRestartButton == null)
                return;

            var text = runRestartButton.GetComponentInChildren<Text>();
            if (text != null)
                text.text = label;
        }

        /// <summary>手牌牌面已写明效果，悬停只补充关键词解释，并放在牌的上方，不遮住旁边的牌。</summary>
        void ShowHandKeywordTooltip(CardInstanceState card, RectTransform anchor) =>
            ShowKeywordTooltip(card, anchor, handCard: true);

        void ShowKeywordTooltip(CardInstanceState card, RectTransform anchor) =>
            ShowKeywordTooltip(card, anchor, handCard: false);

        void ShowKeywordTooltip(CardInstanceState card, RectTransform anchor, bool handCard)
        {
            if (keywordTooltipPanel == null || keywordTooltipText == null || card == null || anchor == null)
            {
                HideKeywordTooltip();
                return;
            }

            var descCard = CardVisualResolver.ResolveForDescription(card, _definitions);
            var stats = BattleUiFormatters.BuildCardStatsLine(
                _session?.Engine?.State, _session?.Engine?.Draft, descCard, definitions: _definitions);
            var keywords = BattleUiFormatters.BuildCardKeywordTooltip(_session?.Engine?.State, descCard, _definitions);
            var body = handCard ? keywords?.Trim()
                : string.IsNullOrWhiteSpace(keywords) ? stats : $"{stats}\n\n{keywords}";
            if (string.IsNullOrWhiteSpace(body))
            {
                HideKeywordTooltip();
                return;
            }

            keywordTooltipText.supportRichText = true;
            keywordTooltipText.fontStyle = FontStyle.Normal;
            keywordTooltipText.alignment = TextAnchor.UpperLeft;
            keywordTooltipText.horizontalOverflow = HorizontalWrapMode.Wrap;
            keywordTooltipText.verticalOverflow = VerticalWrapMode.Overflow;
            keywordTooltipText.text = body;

            ApplyKeywordTooltipPlate();

            var panel = keywordTooltipPanel.transform as RectTransform;
            if (panel == null)
                return;

            // 固定较窄宽度，高度按正文撑开（information plate 上下内边距）
            const float tooltipWidth = UiInfoPlateMetrics.MaxWidth;
            var innerW = UiInfoPlateMetrics.InnerWidth(tooltipWidth);

            keywordTooltipPanel.SetActive(true);
            var preferred = UiInfoPlateMetrics.MeasureHeight(keywordTooltipText, body, innerW);
            panel.sizeDelta = new Vector2(tooltipWidth, Mathf.Max(72f, preferred + UiInfoPlateMetrics.PadY * 2f));
            UiInfoPlateMetrics.ApplyTextInsets(keywordTooltipText.rectTransform);
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
            // 二次测量：避免富文本首次 preferred 偏低
            preferred = UiInfoPlateMetrics.MeasureHeight(keywordTooltipText, body, innerW);
            panel.sizeDelta = new Vector2(tooltipWidth, Mathf.Max(72f, preferred + UiInfoPlateMetrics.PadY * 2f));
            UiInfoPlateMetrics.ApplyTextInsets(keywordTooltipText.rectTransform);
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
            if (handCard)
                PositionTooltipAboveCard(panel, anchor);
            else
                PositionTooltipBesideCard(panel, anchor);

            var battleRoot = transform;
            CombatantTooltipLayer.MountToFront(panel, battleRoot);
            _keywordTooltipAnchor = anchor;
            _keywordTooltipLeftAt = -1f;
        }

        void PositionTooltipBesideCard(RectTransform panel, RectTransform anchor)
        {
            var canvasRt = panel.GetComponentInParent<Canvas>()?.transform as RectTransform;
            if (canvasRt == null)
                return;

            var anchorCorners = new Vector3[4];
            anchor.GetWorldCorners(anchorCorners);
            var anchorRightX = anchorCorners[2].x;
            var anchorCenterY = (anchorCorners[0].y + anchorCorners[1].y) * 0.5f;

            var canvasCorners = new Vector3[4];
            canvasRt.GetWorldCorners(canvasCorners);
            var canvasLeft = canvasCorners[0].x;
            var canvasRight = canvasCorners[2].x;
            var canvasTop = canvasCorners[1].y;
            var canvasBottom = canvasCorners[0].y;

            panel.pivot = new Vector2(0f, 0.5f);
            panel.position = new Vector3(anchorRightX + 16f, anchorCenterY, panel.position.z);
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
            ClampTooltipX(panel, canvasLeft, canvasRight);

            var panelCorners = new Vector3[4];
            panel.GetWorldCorners(panelCorners);

            if (panelCorners[2].x > canvasRight - 12f)
            {
                var anchorLeftX = anchorCorners[0].x;
                panel.pivot = new Vector2(1f, 0.5f);
                panel.position = new Vector3(anchorLeftX - 16f, anchorCenterY, panel.position.z);
                LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
                ClampTooltipX(panel, canvasLeft, canvasRight);
                panel.GetWorldCorners(panelCorners);
            }

            if (panelCorners[1].y > canvasTop - 8f)
            {
                var shift = canvasTop - 8f - panelCorners[1].y;
                panel.position += new Vector3(0f, shift, 0f);
            }
            else if (panelCorners[0].y < canvasBottom + 8f)
            {
                var shift = canvasBottom + 8f - panelCorners[0].y;
                panel.position += new Vector3(0f, shift, 0f);
            }
        }

        void PositionTooltipAboveCard(RectTransform panel, RectTransform anchor)
        {
            var canvasRt = panel.GetComponentInParent<Canvas>()?.transform as RectTransform;
            if (canvasRt == null)
                return;

            var anchorCorners = new Vector3[4];
            anchor.GetWorldCorners(anchorCorners);
            var anchorCenterX = (anchorCorners[0].x + anchorCorners[2].x) * 0.5f;
            var anchorTopY = anchorCorners[1].y;
            var anchorBottomY = anchorCorners[0].y;

            var canvasCorners = new Vector3[4];
            canvasRt.GetWorldCorners(canvasCorners);
            var canvasLeft = canvasCorners[0].x;
            var canvasRight = canvasCorners[2].x;
            var canvasTop = canvasCorners[1].y;

            panel.pivot = new Vector2(0.5f, 0f);
            panel.position = new Vector3(anchorCenterX, anchorTopY + 40f * canvasRt.lossyScale.y, panel.position.z);
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
            ClampTooltipX(panel, canvasLeft, canvasRight);

            var panelCorners = new Vector3[4];
            panel.GetWorldCorners(panelCorners);

            if (panelCorners[1].y > canvasTop - 8f)
            {
                panel.pivot = new Vector2(0.5f, 1f);
                panel.position = new Vector3(panel.position.x, anchorBottomY - 14f, panel.position.z);
                LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
                panel.GetWorldCorners(panelCorners);
            }
        }

        static void ClampTooltipX(RectTransform panel, float canvasLeft, float canvasRight)
        {
            var corners = new Vector3[4];
            panel.GetWorldCorners(corners);
            var shift = 0f;
            if (corners[2].x > canvasRight - 12f)
                shift = canvasRight - 12f - corners[2].x;
            else if (corners[0].x < canvasLeft + 12f)
                shift = canvasLeft + 12f - corners[0].x;

            if (Mathf.Abs(shift) > 0.01f)
                panel.position += new Vector3(shift, 0f, 0f);
        }

        public void HideKeywordTooltip()
        {
            if (keywordTooltipPanel != null)
                keywordTooltipPanel.SetActive(false);
            _keywordTooltipAnchor = null;
            _keywordTooltipLeftAt = -1f;
        }

        void LateUpdate()
        {
            if (keywordTooltipPanel == null || !keywordTooltipPanel.activeSelf)
                return;

            if (_keywordTooltipAnchor == null || !_keywordTooltipAnchor.gameObject.activeInHierarchy)
            {
                HideKeywordTooltip();
                return;
            }

            if (UiPointerUtility.IsOverRectTransform(
                    _keywordTooltipAnchor,
                    UiPointerUtility.GetEventCamera(_keywordTooltipAnchor)))
            {
                _keywordTooltipLeftAt = -1f;
                return;
            }

            if (_keywordTooltipLeftAt < 0f)
                _keywordTooltipLeftAt = Time.unscaledTime;

            if (Time.unscaledTime - _keywordTooltipLeftAt >= KeywordTooltipStaleHideSeconds)
                HideKeywordTooltip();
        }

        void RefreshFelskullChoice(BattleState state)
        {
            if (_felskullChoice == null)
            {
                _felskullChoice = gameObject.AddComponent<FelskullBattleChoiceView>();
            }

            _felskullChoice.EnsureBuilt(transform, _uiIcons);

            if (state != null && state.AwaitingFelskullChoice)
            {
                _felskullChoice.Show(choice =>
                {
                    _session?.ApplyFelskullChoice(choice);
                    Refresh();
                });
                return;
            }

            _felskullChoice.Hide();
        }

        void RefreshPsionicScry(BattleState state)
        {
            if (_psionicScryOverlay == null)
            {
                _psionicScryOverlay = gameObject.AddComponent<PsionicScryOverlayView>();
                _psionicScryOverlay.Initialize(
                    _session,
                    transform,
                    _uiIcons,
                    HandCardPrefab,
                    _catalog,
                    _characterVisuals,
                    _definitions);
            }

            _psionicScryOverlay.Refresh();
        }

        public System.Collections.Generic.IEnumerable<CombatantPortraitView> AllPortraitViews()
        {
            foreach (var slot in playerSlots)
            {
                if (slot?.PortraitView != null)
                    yield return slot.PortraitView;
            }

            foreach (var slot in enemySlots)
            {
                if (slot?.PortraitView != null)
                    yield return slot.PortraitView;
            }
        }

        public void BeginPlanningIdleLoops()
        {
            foreach (var slot in playerSlots)
                slot?.PortraitView?.BeginPlanningIdle();
            foreach (var slot in enemySlots)
                slot?.PortraitView?.BeginPlanningIdle();
        }

        public void StopAllPortraitIdleLoops()
        {
            foreach (var view in AllPortraitViews())
                view?.StopIdleLoop();
        }

        public Vector3 GetDuelCenterWorldPosition(string actorCombatantId = null)
        {
            var playerFeet = GetTeamFeetReference(playerSlots, preferFrontLine: true);
            var enemyFeet = GetTeamFeetReference(enemySlots, preferFrontLine: true);
            var blend = ResolveDuelCenterBlend(actorCombatantId);

            if (playerFeet.HasValue && enemyFeet.HasValue)
            {
                return new Vector3(
                    Mathf.Lerp(playerFeet.Value.x, enemyFeet.Value.x, blend),
                    (playerFeet.Value.y + enemyFeet.Value.y) * 0.5f,
                    (playerFeet.Value.z + enemyFeet.Value.z) * 0.5f);
            }

            var playerStage = transform.Find("PlayerStage");
            var enemyStage = transform.Find("EnemyStage");
            if (playerStage != null && enemyStage != null)
            {
                return new Vector3(
                    Mathf.Lerp(playerStage.position.x, enemyStage.position.x, blend),
                    (playerStage.position.y + enemyStage.position.y) * 0.5f,
                    (playerStage.position.z + enemyStage.position.z) * 0.5f);
            }

            return transform.position;
        }

        float ResolveDuelCenterBlend(string actorCombatantId)
        {
            if (string.IsNullOrEmpty(actorCombatantId))
                return 0.5f;

            var unit = _session?.Engine?.State?.GetCombatant(actorCombatantId);
            if (unit == null)
                return 0.5f;

            if (unit.Team == TeamSide.Enemy && BossCharacterRules.IsBoss(unit.CharacterDefinitionId))
                return 0.56f;

            return 0.5f;
        }

        static Vector3? GetTeamFeetReference(CombatantSlotView[] slots, bool preferFrontLine = false)
        {
            if (slots == null || slots.Length == 0)
                return null;

            var start = preferFrontLine ? 0 : (slots.Length > 1 ? 1 : 0);
            for (var i = 0; i < slots.Length; i++)
            {
                var pick = slots[(start + i) % slots.Length];
                if (pick == null || string.IsNullOrEmpty(pick.PortraitView?.CombatantId))
                    continue;

                return pick.GetFeetWorldPosition();
            }

            return slots[start]?.GetFeetWorldPosition();
        }

        static Vector3? GetTeamDuelReference(CombatantSlotView[] slots) =>
            GetTeamFeetReference(slots);

        void EnsureTutorialCoach()
        {
            if (_tutorialCoach != null)
                return;

            _tutorialCoach = gameObject.AddComponent<TutorialCoachOverlayView>();
            _tutorialCoach.Initialize(transform, _uiIcons);
        }

        RectTransform _tutorialHighlightProxy;

        RectTransform EnsureTutorialHighlightProxy()
        {
            if (_tutorialHighlightProxy != null)
                return _tutorialHighlightProxy;

            var go = new GameObject("TutorialHighlightProxy", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _tutorialHighlightProxy = go.GetComponent<RectTransform>();
            _tutorialHighlightProxy.anchorMin = new Vector2(0.5f, 0.5f);
            _tutorialHighlightProxy.anchorMax = new Vector2(0.5f, 0.5f);
            _tutorialHighlightProxy.pivot = new Vector2(0.5f, 0.5f);
            var img = go.AddComponent<Image>();
            img.color = Color.clear;
            img.raycastTarget = false;
            return _tutorialHighlightProxy;
        }

        RectTransform FitTutorialProxyToRects(System.Collections.Generic.List<RectTransform> targets)
        {
            if (targets == null || targets.Count == 0)
                return null;

            var proxy = EnsureTutorialHighlightProxy();
            var canvas = GetComponentInParent<Canvas>();
            var cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;

            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            var corners = new Vector3[4];
            var any = false;
            for (var i = 0; i < targets.Count; i++)
            {
                var rt = targets[i];
                if (rt == null || !rt.gameObject.activeInHierarchy)
                    continue;

                rt.GetWorldCorners(corners);
                for (var c = 0; c < 4; c++)
                {
                    var screen = RectTransformUtility.WorldToScreenPoint(cam, corners[c]);
                    min = Vector2.Min(min, screen);
                    max = Vector2.Max(max, screen);
                }

                any = true;
            }

            if (!any)
                return targets[0];

            var parent = proxy.parent as RectTransform;
            if (parent == null)
                return targets[0];

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, min, cam, out var localMin)
                || !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, max, cam, out var localMax))
                return targets[0];

            var center = (localMin + localMax) * 0.5f;
            var size = new Vector2(
                Mathf.Abs(localMax.x - localMin.x),
                Mathf.Abs(localMax.y - localMin.y));
            proxy.anchoredPosition = center;
            proxy.sizeDelta = size;
            proxy.gameObject.SetActive(true);
            return proxy;
        }

        public RectTransform GetTutorialEnergyRect()
        {
            EnsurePlanningEnergyHud();
            return HudRoot.Find("EnergyHud") as RectTransform;
        }

        public RectTransform GetTutorialHandRect() =>
            handPanel != null ? handPanel.transform as RectTransform : null;

        public RectTransform GetTutorialConfirmRect() =>
            confirmButton != null ? confirmButton.transform as RectTransform : null;

        public RectTransform GetTutorialPlayActionsRect()
        {
            var list = new System.Collections.Generic.List<RectTransform>(2);
            if (skipButton != null)
                list.Add(skipButton.transform as RectTransform);
            if (confirmButton != null)
                list.Add(confirmButton.transform as RectTransform);
            return FitTutorialProxyToRects(list) ?? GetTutorialConfirmRect();
        }

        public RectTransform GetTutorialActionOrderRect()
        {
            EnsureActionOrderBar();
            return _actionOrderBar != null ? _actionOrderBar.PanelRect : null;
        }

        public RectTransform GetTutorialFirstActionOrderEntryRect()
        {
            EnsureActionOrderBar();
            if (_actionOrderBar == null)
                return null;

            var parts = new System.Collections.Generic.List<RectTransform>(3);
            _actionOrderBar.CollectEntryHighlightRects(0, parts);
            if (parts.Count == 0)
                return _actionOrderBar.GetEntryRect(0);
            return FitTutorialProxyToRects(parts) ?? _actionOrderBar.GetEntryRect(0);
        }

        public RectTransform GetTutorialHandCardRect(string definitionId)
        {
            if (handPanel == null || string.IsNullOrEmpty(definitionId))
                return null;
            return handPanel.GetCardRectByDefinitionId(definitionId, _session?.Engine?.State);
        }

        public RectTransform GetTutorialRewardRowRect()
        {
            EnsureExpeditionOverlays();
            return _postBattleOverlay != null ? _postBattleOverlay.RewardRowRect : null;
        }

        public RectTransform GetTutorialRewardGoldRect()
        {
            EnsureExpeditionOverlays();
            return _postBattleOverlay != null ? _postBattleOverlay.TutorialGoldClaimRect : null;
        }

        public RectTransform GetTutorialRewardPackRect()
        {
            EnsureExpeditionOverlays();
            return _postBattleOverlay != null ? _postBattleOverlay.TutorialPackClaimRect : null;
        }

        public bool IsInventoryOpenForTutorial() =>
            _inventoryPanel != null && _inventoryPanel.IsOpen;

        public bool IsCardPackOverlayOpen() =>
            _cardPackPickOverlay != null
            && _session?.Expedition?.Run?.PendingCardPackOffer != null;

        public RectTransform GetTutorialEnemyIntentRect()
        {
            if (enemyIntentPanel != null)
                return enemyIntentPanel.transform as RectTransform;
            return transform.Find("HudChromeRoot/EnemyIntentPanel") as RectTransform
                   ?? transform.Find("EnemyIntentPanel") as RectTransform;
        }

        public RectTransform GetTutorialInventoryButtonRect() =>
            _inventoryButton != null ? _inventoryButton.transform as RectTransform : null;

        public RectTransform GetTutorialConsumableStripRect() =>
            _inventoryPanel != null && _inventoryPanel.IsOpen
                ? _inventoryPanel.ConsumableStripRect
                : null;

        public RectTransform GetTutorialFirstConsumableSlotRect() =>
            _inventoryPanel != null && _inventoryPanel.IsOpen
                ? _inventoryPanel.FirstConsumableSlotRect
                : null;

        public RectTransform GetTutorialAltarEngravingButtonRect()
        {
            EnsureExpeditionOverlays();
            return _altarOverlay != null ? _altarOverlay.EngravingHubButtonRect : null;
        }

        public bool IsAltarHubForTutorial() =>
            _altarOverlay != null && _altarOverlay.IsHubScreen;

        public bool IsAltarEngravingForTutorial() =>
            _altarOverlay != null && _altarOverlay.IsEngravingScreen;

        public RectTransform GetTutorialPlayerHpHeartsRect()
        {
            var list = new System.Collections.Generic.List<RectTransform>(3);
            if (playerSlots == null)
                return null;

            for (var i = 0; i < playerSlots.Length; i++)
            {
                var hp = playerSlots[i] != null ? playerSlots[i].GetHpChipRect() : null;
                if (hp != null)
                    list.Add(hp);
            }

            return FitTutorialProxyToRects(list);
        }

        public RectTransform GetTutorialPlayerFootHudRect()
        {
            var list = new System.Collections.Generic.List<RectTransform>(3);
            if (playerSlots == null)
                return null;

            for (var i = 0; i < playerSlots.Length; i++)
            {
                var foot = playerSlots[i] != null ? playerSlots[i].GetFootHudRect() : null;
                if (foot != null)
                    list.Add(foot);
            }

            return FitTutorialProxyToRects(list) ?? GetTutorialPlayerHpHeartsRect();
        }

        public void OpenInventoryForTutorial()
        {
            EnsureInventoryHud();
            if (_inventoryPanel != null && !_inventoryPanel.IsOpen)
                _inventoryPanel.Show();
        }
    }
}
