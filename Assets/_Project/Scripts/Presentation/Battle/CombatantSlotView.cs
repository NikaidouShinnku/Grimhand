using System;
using System.Collections.Generic;
using Grimhand.Battle.Model;
using Grimhand.Battle.Rules;
using Grimhand.Content;
using Grimhand.Expedition;
using Grimhand.Expedition.Model;
using Grimhand.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    public sealed class CombatantSlotView : MonoBehaviour
    {
        /// <summary>显示点击判定框（PortraitHit）与站位槽带宽，便于核对站位。</summary>
        public static bool ShowJudgmentGhosts = false;

        static readonly Color HoverTint = new(1.08f, 1.08f, 1.08f, 1f);
        static readonly Color DeadTint = new(0.35f, 0.35f, 0.35f, 1f);
        const string TargetOutlineLayerName = "TargetWhiteOutline";
        const string WhiteSilhouetteShaderName = "UI/GrimhandWhiteSilhouette";
        /// <summary>可选目标：立绘等比微放大垫底。</summary>
        const float TargetOutlineScaleMul = 1.08f;
        static readonly Color TargetOutlineTint = new(0.78f, 0.78f, 0.80f, 1f);
        static Material _whiteSilhouetteMaterial;

        const float PlayerPortraitScale = 2.28f;
        const float EnemyPortraitScale = 1.28f;
        const float ElevatedEnemyPortraitScale = 1.62f;
        const float AbyssEnemyPortraitScale = 2.15f;
        const float BossEnemyPortraitScale = 2.35f;
        /// <summary>六人共用脚线（贴地）；敌人位置为基准，玩家靠额外下移对齐。</summary>
        const float UnifiedFeetLine = 0.02f;
        const float PlayerFeetLine = UnifiedFeetLine;
        const float EnemyFeetLine = UnifiedFeetLine;
        /// <summary>Boss 敌人与玩家共用地面线，保证血条水平对齐。</summary>
        const float BossEnemyFeetLine = UnifiedFeetLine;
        /// <summary>玩家立绘 sprite 留白较多，额外下移到与敌人脚线对齐。</summary>
        const float PlayerPortraitExtraDownPx = -112f;
        const float BossEnemyPortraitExtraDownPx = PlayerPortraitExtraDownPx;
        const float PortraitTop = 0.88f;
        const float FootStatusDropPx = 2f;
        const float PlayerFootHudDropPx = 54f;
        const float HoverScaleMul = 1.07f;
        const float TargetScaleMul = 1.05f;
        const float HitboxPadding = 2f;
        /// <summary>判定框相对立绘可视宽度的比例（贴近身体，避免邻槽误点）。</summary>
        const float JudgmentWidthScale = 0.68f;
        const float JudgmentHeightScale = 0.88f;
        /// <summary>判定框最大不超过 PortraitRoot 宽度的该比例。</summary>
        const float JudgmentMaxWidthRatio = 0.36f;
        /// <summary>战士立绘重心偏右，判定框略右移以盖住躯干。</summary>
        const float WarriorJudgmentOffsetX = 12f;

        [SerializeField] Image background;
        [SerializeField] Image targetHighlight;
        [SerializeField] RectTransform portraitRoot;
        [SerializeField] Image portraitImage;
        [SerializeField] Text slotLabel;
        [SerializeField] Text bodyText;
        [SerializeField] Text nameText;
        Color? _nameColor;
        [SerializeField] UnitStatsRowView statsRow;
        [SerializeField] Button selectButton;
        [SerializeField] TeamSide team;
        [SerializeField] FormationSlot formationSlot;

        RectTransform _portraitHit;
        Image _targetOutlineImage;
        Image _hitboxGhostFill;
        Image _slotGhostBorder;
        Text _slotGhostLabel;
        CombatantDetailPopupView _detailPopup;
        Action<CombatantState> _hoverPreviewEnter;
        Action _hoverPreviewExit;
        CombatantPortraitView _portraitView;
        CombatantFootStatusIconsView _footStatusIcons;
        CombatantState _currentUnit;
        BattleUiIconCatalogSO _currentIcons;
        CharacterVisualCatalogSO _currentVisuals;
        BattleSession _session;
        PresentationSnapshot _presentation;

        string _combatantId;
        bool _hovered;
        bool _targetMode;
        bool _ownerHighlight;
        bool _isValidTarget;
        bool _displayAlive = true;
        bool _showExpBar;
        float _hoverLeftAt = -1f;
        const float HoverStaleHideSeconds = 1f;
        Vector3 _basePortraitScale = Vector3.one;
        float _presentationYOffsetLocal;
        string _hpBarLayoutCombatantId;
        bool _enemyLayoutLocked;
        string _displayedCharacterDefinitionId;
        float _unifiedHpBarWorldY;
        float _unifiedFeetWorldY;
        Vector3 _footWorldOffsetFromPortraitFoot;

        public float GetHpBarWorldY()
        {
            if (statsRow != null)
                return statsRow.transform.position.y;

            var footRoot = transform.Find("FootStatusRoot");
            return footRoot != null ? footRoot.position.y : transform.position.y;
        }

        public void InvalidateEnemyHpBarLayout()
        {
            _enemyLayoutLocked = false;
            _hpBarLayoutCombatantId = null;
            // 不要清 _displayedCharacterDefinitionId：召唤刷新时否则会误判角色更换并 ApplyStatusAnchorLayout 把中央立绘瞬移回槽
            _unifiedHpBarWorldY = 0f;
            _unifiedFeetWorldY = 0f;
            _footWorldOffsetFromPortraitFoot = Vector3.zero;
        }

        public void EnsureFixedEnemyHpBarLayout(float playerHpBarWorldY,float? playerFeetWorldY=null)
        {
            if (team != TeamSide.Enemy || string.IsNullOrEmpty(_combatantId))
                return;

            // 立绘在中央演出时不要改位置/重录 home（召唤刷新等会触发）
            if (_portraitView != null && (_portraitView.IsAwayFromHome || _portraitView.IsAnimating))
            {
                ApplyFootFollowPortrait();
                return;
            }

            if (_enemyLayoutLocked && _hpBarLayoutCombatantId == _combatantId)
            {
                SyncEnemyLayoutAfterPresentation();
                return;
            }

            ApplyStatusAnchorLayout();
            ApplyPortraitMirror();
            ApplyInteractionBounds(_currentVisuals?.GetPortrait(_currentUnit?.CharacterDefinitionId));
            AlignStatusBelowPortrait();

            var footRoot = transform.Find("FootStatusRoot") as RectTransform;
            if (footRoot == null)
                return;

            // A judgment box ends around the shins, not at the visible feet.
            // Ground the sprite first; position the independent HUD afterwards.
            var deltaWorld = (playerFeetWorldY??playerHpBarWorldY) - GetPortraitFootWorldPosition().y;
            if (Mathf.Abs(deltaWorld) > 0.01f && portraitRoot != null)
                portraitRoot.position += new Vector3(0f, deltaWorld, 0f);

            _unifiedHpBarWorldY = playerHpBarWorldY;
            _unifiedFeetWorldY = playerFeetWorldY??playerHpBarWorldY;
            _hpBarLayoutCombatantId = _combatantId;
            _enemyLayoutLocked = true;

            var footPos = footRoot.position;
            footRoot.position = new Vector3(footPos.x, _unifiedHpBarWorldY, footPos.z);
            _footWorldOffsetFromPortraitFoot = footRoot.position - GetPortraitFootWorldPosition();

            _portraitView?.RecaptureHomePosition();
        }

        public void SyncEnemyLayoutAfterPresentation()
        {
            if (team != TeamSide.Enemy || !_enemyLayoutLocked)
                return;

            if (_portraitView != null && (_portraitView.IsAwayFromHome || _portraitView.IsAnimating))
                ApplyFootFollowPortrait();
            else
            {
                _portraitView?.RestoreHomePosition();
                ApplyIdleEnemyFootLayout();
            }
        }

        public float WorldDeltaYToLocal(float worldDeltaY)
        {
            var slotRt = transform as RectTransform;
            if (slotRt == null)
                return worldDeltaY;

            return slotRt.InverseTransformVector(new Vector3(0f, worldDeltaY, 0f)).y;
        }

        public void Configure(FormationSlot slot, TeamSide teamSide, string rowLabel, bool mirror = false)
        {
            formationSlot = slot;
            team = teamSide;
            // 忽略 mirror 参数：原画已朝向场地中央，不镜像
            ApplyPortraitMirror();
            ApplyDrawOrder();
            ApplyStatusAnchorLayout();
            if (slotLabel != null)
                slotLabel.gameObject.SetActive(false);
        }

        void Awake()
        {
            if (formationSlot == 0)
                TryInferSlotFromName();
            // 不再按阵营默认镜像：原画已面向场地中央
            ApplyStatusAnchorLayout();
            ApplyPortraitMirror();
            EnsurePortraitInteraction();
            EnsurePortraitView();
            EnsureDetailPopup();
            EnsureStatusTextStyle();
            ApplyDrawOrder();
        }

        void LateUpdate()
        {
            // 战斗结束/遮罩盖住时 PointerExit 可能丢失，超时清掉残留信息框
            SyncHoverWithPointer();

            if (ShowsOutline)
                SyncTargetOutlineLayer();

            if (_portraitView == null || _currentUnit == null)
                return;

            if (team == TeamSide.Player && (_portraitView.IsAnimating || _portraitView.IsAwayFromHome))
                AlignStatusBelowPortrait();
            else if (team == TeamSide.Enemy
                     && _enemyLayoutLocked
                     && (_portraitView.IsAnimating || _portraitView.IsAwayFromHome))
                ApplyEnemyFootDuringAnimation();
            else if(team==TeamSide.Enemy&&_enemyLayoutLocked)
                ApplyIdleEnemyFootLayout();
        }

        void TryInferSlotFromName()
        {
            var n = gameObject.name;
            if (n.Contains("Front")) formationSlot = FormationSlot.Front;
            else if (n.Contains("Middle")) formationSlot = FormationSlot.Middle;
            else if (n.Contains("Back")) formationSlot = FormationSlot.Back;

            var parent = transform.parent;
            if (parent != null)
            {
                if (parent.name.Contains("Enemy")) team = TeamSide.Enemy;
                else if (parent.name.Contains("Player")) team = TeamSide.Player;
            }
        }

        void EnsurePortraitInteraction()
        {
            if (portraitRoot == null)
                portraitRoot = transform.Find("PortraitRoot") as RectTransform;
            if (portraitImage == null && portraitRoot != null)
                portraitImage = portraitRoot.Find("Portrait")?.GetComponent<Image>();

            if (targetHighlight == null && portraitRoot != null)
                targetHighlight = portraitRoot.Find("TargetHighlight")?.GetComponent<Image>();

            if (portraitRoot == null || portraitImage == null)
                return;

            portraitImage.raycastTarget = false;

            // 立绘本体上的 Outline 会复制彩色贴图 → 虚影；改用纯白剪影层再描边
            var legacyOutline = portraitImage.GetComponent<Outline>();
            if (legacyOutline != null)
                Destroy(legacyOutline);
            EnsureTargetOutlineLayer();

            if (targetHighlight != null)
            {
                targetHighlight.gameObject.SetActive(false);
                targetHighlight.raycastTarget = false;
            }

            _portraitHit = portraitRoot.Find("PortraitHit") as RectTransform;
            if (_portraitHit == null)
            {
                var hitGo = new GameObject("PortraitHit", typeof(RectTransform), typeof(Image));
                hitGo.transform.SetParent(portraitRoot, false);
                _portraitHit = hitGo.GetComponent<RectTransform>();
            }

            var hit = _portraitHit.GetComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = true;

            var slotButton = GetComponent<Button>();
            if (slotButton != null)
            {
                slotButton.onClick.RemoveAllListeners();
                slotButton.interactable = false;
                slotButton.enabled = false;
                Destroy(slotButton);
            }

            if (background != null)
                background.raycastTarget = false;

            selectButton = hit.GetComponent<Button>();
            if (selectButton == null)
                selectButton = hit.gameObject.AddComponent<Button>();

            selectButton.targetGraphic = hit;
            selectButton.transition = Selectable.Transition.None;

            EnsureHoverEvents(hit.gameObject);
            EnsureJudgmentGhostVisuals();
        }

        void EnsureJudgmentGhostVisuals()
        {
            if (_portraitHit == null)
                return;

            if (_hitboxGhostFill == null)
            {
                var existing = _portraitHit.Find("HitboxGhost");
                if (existing != null)
                    _hitboxGhostFill = existing.GetComponent<Image>();
                else
                {
                    var go = new GameObject("HitboxGhost", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    go.transform.SetParent(_portraitHit, false);
                    var rt = go.GetComponent<RectTransform>();
                    rt.anchorMin = Vector2.zero;
                    rt.anchorMax = Vector2.one;
                    rt.offsetMin = Vector2.zero;
                    rt.offsetMax = Vector2.zero;
                    _hitboxGhostFill = go.GetComponent<Image>();
                    _hitboxGhostFill.raycastTarget = false;
                    var outline = go.AddComponent<Outline>();
                    outline.effectColor = new Color(0.15f, 1f, 0.45f, 0.95f);
                    outline.effectDistance = new Vector2(2f, -2f);
                }
            }

            _hitboxGhostFill.color = new Color(0.2f, 1f, 0.45f, 0.22f);

            var slotRt = transform as RectTransform;
            if (slotRt != null && _slotGhostBorder == null)
            {
                var existing = transform.Find("SlotBandGhost");
                if (existing != null)
                    _slotGhostBorder = existing.GetComponent<Image>();
                else
                {
                    var go = new GameObject("SlotBandGhost", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    go.transform.SetParent(transform, false);
                    go.transform.SetAsFirstSibling();
                    var rt = go.GetComponent<RectTransform>();
                    rt.anchorMin = Vector2.zero;
                    rt.anchorMax = Vector2.one;
                    rt.offsetMin = Vector2.zero;
                    rt.offsetMax = Vector2.zero;
                    _slotGhostBorder = go.GetComponent<Image>();
                    _slotGhostBorder.raycastTarget = false;
                    var outline = go.AddComponent<Outline>();
                    outline.effectColor = new Color(1f, 0.85f, 0.2f, 0.9f);
                    outline.effectDistance = new Vector2(3f, -3f);
                }
            }

            if (_slotGhostBorder != null)
                _slotGhostBorder.color = new Color(1f, 0.9f, 0.2f, 0.08f);

            if (_slotGhostLabel == null && slotRt != null)
            {
                var existing = transform.Find("SlotBandGhostLabel");
                if (existing != null)
                    _slotGhostLabel = existing.GetComponent<Text>();
                else
                {
                    var go = new GameObject("SlotBandGhostLabel", typeof(RectTransform), typeof(Text));
                    go.transform.SetParent(transform, false);
                    var rt = go.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(0.5f, 1f);
                    rt.anchorMax = new Vector2(0.5f, 1f);
                    rt.pivot = new Vector2(0.5f, 1f);
                    rt.anchoredPosition = new Vector2(0f, -4f);
                    rt.sizeDelta = new Vector2(220f, 36f);
                    _slotGhostLabel = go.GetComponent<Text>();
                    _slotGhostLabel.font = Grimhand.Presentation.UiFonts.Body;
                    _slotGhostLabel.fontSize = 18;
                    _slotGhostLabel.fontStyle = FontStyle.Bold;
                    _slotGhostLabel.alignment = TextAnchor.UpperCenter;
                    _slotGhostLabel.color = new Color(1f, 0.95f, 0.35f, 0.95f);
                    _slotGhostLabel.raycastTarget = false;
                    var outline = go.AddComponent<Outline>();
                    outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
                    outline.effectDistance = new Vector2(1f, -1f);
                }
            }

            RefreshJudgmentGhostVisuals(null);
        }

        void RefreshJudgmentGhostVisuals(CombatantState unit)
        {
            var show = ShowJudgmentGhosts && unit != null;
            if (_hitboxGhostFill != null)
                _hitboxGhostFill.gameObject.SetActive(show);
            // 槽带宽虚影易误导；只显示真正的点击判定框。
            if (_slotGhostBorder != null)
                _slotGhostBorder.gameObject.SetActive(false);
            if (_slotGhostLabel != null)
            {
                _slotGhostLabel.gameObject.SetActive(show);
                if (show)
                {
                    var slotName = BattleUiFormatters.SlotLabel(formationSlot);
                    var hitSize = _portraitHit != null ? _portraitHit.rect.size : Vector2.zero;
                    _slotGhostLabel.text = $"{slotName} 判定 {hitSize.x:0}×{hitSize.y:0}";
                }
            }
        }

        void EnsureHoverEvents(GameObject hitObject)
        {
            var trigger = hitObject.GetComponent<EventTrigger>() ?? hitObject.AddComponent<EventTrigger>();

            trigger.triggers.RemoveAll(entry =>
                entry.eventID == EventTriggerType.PointerEnter ||
                entry.eventID == EventTriggerType.PointerExit);

            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => OnPortraitPointerEnter());
            trigger.triggers.Add(enter);

            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => OnPortraitPointerExit());
            trigger.triggers.Add(exit);
        }

        void EnsurePortraitView()
        {
            if (_portraitView == null)
                _portraitView = GetComponent<CombatantPortraitView>() ?? gameObject.AddComponent<CombatantPortraitView>();

            if (portraitRoot == null)
                portraitRoot = transform.Find("PortraitRoot") as RectTransform;
            if (portraitImage == null && portraitRoot != null)
                portraitImage = portraitRoot.Find("Portrait")?.GetComponent<Image>();

            _portraitView.Bind(null, portraitImage, portraitRoot, transform as RectTransform, team);
        }

        public CombatantPortraitView PortraitView => _portraitView;
        public string CombatantId => _combatantId;

        void ApplyIdleEnemyFootLayout()
        {
            if (team != TeamSide.Enemy || !_enemyLayoutLocked)
                return;

            if (_portraitView != null && !_portraitView.IsAwayFromHome && !_portraitView.IsAnimating)
                _portraitView.RestoreHomePosition();

            if(portraitRoot!=null)
            {
                // Keep pose/hover/target scaling on the captured ground line.
                var dy=_unifiedFeetWorldY-GetPortraitFootWorldPosition().y;
                if(Mathf.Abs(dy)>.01f)portraitRoot.position+=new Vector3(0,dy,0);
                _portraitView?.RecaptureHomePosition();
            }

            ApplyFootFollowPortrait();
        }

        void ApplyFootFollowPortrait()
        {
            var footRoot = transform.Find("FootStatusRoot") as RectTransform;
            if (footRoot == null)
                return;

            var targetWorld = GetPortraitFootWorldPosition() + _footWorldOffsetFromPortraitFoot;

            var slotRt = transform as RectTransform;
            if (slotRt == null)
            {
                footRoot.position = targetWorld;
                return;
            }

            var canvas = slotRt.GetComponentInParent<Canvas>();
            var cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    slotRt, targetWorld, cam, out var localFoot))
            {
                footRoot.position = targetWorld;
                return;
            }

            footRoot.anchorMin = new Vector2(0.5f, 0.5f);
            footRoot.anchorMax = new Vector2(0.5f, 0.5f);
            footRoot.pivot = new Vector2(0.5f, 0f);
            footRoot.anchoredPosition = localFoot;
            footRoot.localScale = Vector3.one;
        }

        void ApplyFootStatusLayout()
        {
            if (team == TeamSide.Enemy && _enemyLayoutLocked)
            {
                if (_portraitView != null && (_portraitView.IsAnimating || _portraitView.IsAwayFromHome))
                    ApplyFootFollowPortrait();
                else
                    ApplyIdleEnemyFootLayout();
                return;
            }

            AlignStatusBelowPortrait();
        }

        Vector3 GetPortraitFootWorldPosition()
        {
            if(team==TeamSide.Player&&portraitRoot!=null)
                return PlayerPortraitLayout.GroundWorldPosition(portraitRoot,_currentVisuals);
            if(portraitImage?.sprite!=null)
                return PlayerPortraitLayout.VisibleSpriteFootWorldPosition(portraitImage);
            var hitRect = _portraitHit != null ? _portraitHit : portraitRoot;
            if (hitRect == null)
                return Vector3.zero;

            var corners = new Vector3[4];
            hitRect.GetWorldCorners(corners);
            return new Vector3(
                (corners[0].x + corners[2].x) * 0.5f,
                corners[0].y,
                corners[0].z);
        }

        void ApplyEnemyFootDuringAnimation()
        {
            ApplyFootFollowPortrait();
        }

        void EnsureDetailPopup()
        {
            if (_detailPopup != null)
                return;

            _detailPopup = GetComponent<CombatantDetailPopupView>();
            if (_detailPopup == null)
                _detailPopup = gameObject.AddComponent<CombatantDetailPopupView>();

            _detailPopup.EnsureBuilt(transform, team);
        }

        void EnsureStatusTextStyle()
        {
            if (bodyText != null)
                bodyText.gameObject.SetActive(false);

            if (nameText != null)
            {
                nameText.fontSize = Mathf.Max(nameText.fontSize, 18);
                EnsureOutline(nameText, new Color(0f, 0f, 0f, 0.9f));
            }
        }

        static void EnsureOutline(Text text, Color effectColor)
        {
            if (text.GetComponent<Outline>() != null)
                return;

            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = effectColor;
            outline.effectDistance = new Vector2(1.5f, -1.5f);
        }

        bool IsBossEnemyPortrait()
        {
            if (_currentUnit == null)
                return false;

            return BossCharacterRules.IsBoss(_currentUnit.CharacterDefinitionId);
        }

        float ResolveFeetLine()
        {
            if (team == TeamSide.Player)
                return PlayerFeetLine;

            return IsBossEnemyPortrait() ? BossEnemyFeetLine : EnemyFeetLine;
        }

        float ResolvePortraitExtraDownPx()
        {
            if (team == TeamSide.Player)
                return PlayerPortraitExtraDownPx;

            return IsBossEnemyPortrait() ? BossEnemyPortraitExtraDownPx : 0f;
        }

        float ResolvePortraitScale()
        {
            var scale = team switch
            {
                TeamSide.Player => PlayerPortraitScale,
                _ when IsBossEnemyPortrait() => BossEnemyPortraitScale,
                _ when _currentUnit != null && MinionTraitCatalog.IsAbyssRegionCharacter(_currentUnit.CharacterDefinitionId)
                    => AbyssEnemyPortraitScale,
                _ when _currentUnit != null && MinionTraitCatalog.UsesElevatedPortraitScale(_currentUnit.CharacterDefinitionId)
                    => ElevatedEnemyPortraitScale,
                _ => EnemyPortraitScale
            };

            if (_currentUnit != null && _currentVisuals != null)
                scale *= _currentVisuals.GetPortraitScaleMultiplier(_currentUnit.CharacterDefinitionId);

            return scale;
        }

        bool ResolveMirrorPortrait()
        {
            // 立绘朝向由原画保证：玩家朝右、敌人朝左，一律不镜像。
            return false;
        }

        void ApplyPortraitMirror()
        {
            if (portraitRoot == null)
                return;

            var scale = ResolvePortraitScale();
            var mirror = ResolveMirrorPortrait();
            _basePortraitScale = mirror
                ? new Vector3(-scale, scale, 1f)
                : new Vector3(scale, scale, 1f);

            ApplyPortraitScale();
        }

        void ApplyPortraitScale()
        {
            if (portraitRoot == null)
                return;

            var mul = 1f;
            if (_targetMode && _isValidTarget)
                mul = TargetScaleMul;
            if (_hovered)
                mul *= HoverScaleMul;

            portraitRoot.localScale = new Vector3(
                _basePortraitScale.x * mul,
                _basePortraitScale.y * mul,
                1f);
        }

        void ApplyDrawOrder()
        {
            var order = formationSlot switch
            {
                FormationSlot.Front => 2,
                FormationSlot.Middle => 1,
                _ => 0
            };
            transform.SetSiblingIndex(order);
        }

        public void ApplyPortraitScaleFromRuntime()
        {
            if (_currentUnit == null && string.IsNullOrEmpty(_combatantId))
                return;

            if (_enemyLayoutLocked)
            {
                ApplyPortraitMirror();
                SyncEnemyLayoutAfterPresentation();
                return;
            }

            ApplyStatusAnchorLayout();
            ApplyPortraitMirror();
            _portraitView?.RecaptureHomeIfIdle();
        }

        public void ApplyStatusAnchorLayout()
        {
            if (portraitRoot == null)
                portraitRoot = transform.Find("PortraitRoot") as RectTransform;

            if (portraitRoot != null)
            {
                var feetLine = ResolveFeetLine();
                portraitRoot.localScale = Vector3.one;
                portraitRoot.anchorMin = new Vector2(0.04f, feetLine);
                portraitRoot.anchorMax = new Vector2(0.96f, PortraitTop);
                portraitRoot.pivot = new Vector2(0.5f, 0f);
                portraitRoot.offsetMin = Vector2.zero;
                portraitRoot.offsetMax = Vector2.zero;
                portraitRoot.anchoredPosition = new Vector2(0f, ResolvePortraitExtraDownPx() + _presentationYOffsetLocal);
            }

            var footRoot = transform.Find("FootStatusRoot") as RectTransform;
            if (footRoot == null)
            {
                var footGo = new GameObject("FootStatusRoot", typeof(RectTransform));
                footGo.transform.SetParent(transform, false);
                footRoot = footGo.GetComponent<RectTransform>();
            }

            footRoot.pivot = new Vector2(0.5f, 0f);
            footRoot.sizeDelta = new Vector2(160f, 72f);

            if (nameText != null)
            {
                var rt = nameText.rectTransform;
                rt.SetParent(footRoot, false);
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(0f, 28f);
                rt.sizeDelta = new Vector2(0f, 18f);
            }

            if (statsRow != null)
            {
                var rt = statsRow.transform as RectTransform;
                if (rt != null)
                {
                    rt.SetParent(footRoot, false);
                    rt.anchorMin = new Vector2(0.5f, 0f);
                    rt.anchorMax = new Vector2(0.5f, 0f);
                    rt.pivot = new Vector2(0.5f, 0f);
                    rt.anchoredPosition = new Vector2(0f, 0f);
                    rt.sizeDelta = new Vector2(148f, 32f);
                }
            }

            if (bodyText != null)
            {
                var rt = bodyText.rectTransform;
                rt.SetParent(footRoot, false);
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(0f, 58f);
                rt.sizeDelta = new Vector2(0f, 36f);
            }

            EnsureFootStatusIcons(footRoot);
        }

        void EnsureFootStatusIcons(RectTransform footRoot)
        {
            if (_footStatusIcons == null)
                _footStatusIcons = GetComponent<CombatantFootStatusIconsView>()
                                   ?? gameObject.AddComponent<CombatantFootStatusIconsView>();

            _footStatusIcons.EnsureBuilt(footRoot);
        }

        public Vector3 GetFeetWorldPosition()
        {
            if(team==TeamSide.Player&&portraitRoot!=null)
                return PlayerPortraitLayout.GroundWorldPosition(portraitRoot,_currentVisuals);
            if(portraitImage?.sprite!=null)
                return PlayerPortraitLayout.VisibleSpriteFootWorldPosition(portraitImage);
            if (_portraitHit != null)
            {
                var corners = new Vector3[4];
                _portraitHit.GetWorldCorners(corners);
                return new Vector3(
                    (corners[0].x + corners[2].x) * 0.5f,
                    corners[0].y,
                    corners[0].z);
            }

            if (portraitRoot != null)
            {
                var corners = new Vector3[4];
                portraitRoot.GetWorldCorners(corners);
                return new Vector3(
                    (corners[0].x + corners[2].x) * 0.5f,
                    corners[0].y,
                    corners[0].z);
            }

            return transform.position;
        }

        public RectTransform GetHpChipRect()
        {
            if (statsRow == null)
                statsRow = GetComponentInChildren<UnitStatsRowView>(true);
            return statsRow != null ? statsRow.HpChipRect : null;
        }

        public RectTransform GetFootHudRect()
        {
            var footRoot = transform.Find("FootStatusRoot") as RectTransform;
            if (footRoot != null)
                return footRoot;

            if (statsRow == null)
                statsRow = GetComponentInChildren<UnitStatsRowView>(true);
            return statsRow != null ? statsRow.transform as RectTransform : null;
        }

        public RectTransform GetStatusIconsRect()
        {
            if (_footStatusIcons == null)
                _footStatusIcons = GetComponent<CombatantFootStatusIconsView>();
            var icons = _footStatusIcons != null ? _footStatusIcons.IconsRowRect : null;
            if (icons != null)
                return icons;
            return GetFootHudRect();
        }

        public Vector3 GetDuelReferenceWorldPosition() => GetFeetWorldPosition();

        public void SetHoverPreviewCallbacks(Action<CombatantState> onEnter, Action onExit)
        {
            _hoverPreviewEnter = onEnter;
            _hoverPreviewExit = onExit;
        }

        public void SetSelectHandler(System.Action<string> onSelect)
        {
            if (selectButton == null)
                return;

            selectButton.onClick.RemoveAllListeners();
            selectButton.onClick.AddListener(() =>
            {
                if (string.IsNullOrEmpty(_combatantId) || !_targetMode || !_isValidTarget)
                    return;

                onSelect?.Invoke(_combatantId);
            });
        }

        public void DismissHoverDetail()
        {
            if (!_hovered)
            {
                _detailPopup?.SetVisible(false);
                return;
            }

            OnPortraitPointerExit();
        }

        public void Refresh(
            BattleState state,
            bool targetMode,
            System.Collections.Generic.IReadOnlyList<CombatantState> validTargets,
            CharacterVisualCatalogSO visuals,
            BattleUiIconCatalogSO uiIcons,
            PresentationSnapshot presentation = null,
            bool showExpBar = false,
            BattleSession session = null)
        {
            // 先写入本帧快照，FindCombatant 才能按演出进度选单位（召唤/囚笼替换）
            _presentation = presentation;
            _session = session;

            var unit = FindCombatant(state);
            var previousCharacterId = _displayedCharacterDefinitionId;
            var displayAlivePreview = unit != null
                && (presentation != null ? presentation.IsAlive(unit.Id) : unit.IsAlive);

            if (unit?.Id != _hpBarLayoutCombatantId
                || (unit != null
                    && displayAlivePreview
                    && unit.CharacterDefinitionId != _displayedCharacterDefinitionId))
                InvalidateEnemyHpBarLayout();

            if (unit != null && displayAlivePreview)
                _displayedCharacterDefinitionId = unit.CharacterDefinitionId;
            else if (unit == null)
                _displayedCharacterDefinitionId = null;

            var characterChanged = unit != null
                && displayAlivePreview
                && previousCharacterId != unit.CharacterDefinitionId;

            _currentUnit = unit;
            _currentIcons = uiIcons;
            _currentVisuals = visuals;
            _combatantId = unit?.Id;
            _targetMode = targetMode;

            var allowHoverDetail = session == null
                                   || !session.IsExpeditionMode
                                   || session.Expedition.Run.Phase == ExpeditionPhase.InBattle;
            if (!allowHoverDetail)
                DismissHoverDetail();

            // 中央演出中绝不重置锚点/home；停 idle 后到 MoveToCenter 前也要保住布局，避免 Refresh 把缩放打乱。
            var preservePortraitLayout = _portraitView != null
                && (_portraitView.IsAwayFromHome
                    || _portraitView.IsAnimating
                    || _portraitView.ShouldHoldDisplaySprite
                    || (_session != null && _session.PresentationLocked));
            if (!preservePortraitLayout)
            {
                if (!_enemyLayoutLocked)
                    ApplyStatusAnchorLayout();

                ApplyPortraitMirror();

                if (team == TeamSide.Enemy && _enemyLayoutLocked)
                    _portraitView?.RestoreHomePosition();
            }

            var displayAlive = unit != null
                && (presentation != null ? presentation.IsAlive(unit.Id) : unit.IsAlive);
            _displayAlive = displayAlive;
            int? hpOverride = null;
            int? maxHpOverride = null;
            int? blockOverride = null;
            var ironWallPending = 0;
            if (presentation != null && unit != null)
            {
                hpOverride = presentation.GetHp(unit.Id);
                maxHpOverride = presentation.GetMaxHp(unit.Id);
                blockOverride = presentation.GetBlock(unit.Id);
                ironWallPending = presentation.GetIronWallPendingAttackBonus(unit.Id);
            }
            else if (unit != null)
            {
                ironWallPending = unit.TalentIronWallPendingDamageBonus;
            }

            _isValidTarget = false;
            if (targetMode && unit != null && validTargets != null)
            {
                foreach (var t in validTargets)
                {
                    if (t.Id == unit.Id)
                    {
                        _isValidTarget = true;
                        break;
                    }
                }
            }

            if (background != null)
                background.color = new Color(1f, 1f, 1f, 0f);

            Sprite sprite = null;
            if (portraitImage != null)
            {
                if (unit == null)
                {
                    portraitImage.enabled = false;
                    portraitImage.sprite = null;
                    _portraitView?.StopIdleLoop();
                }
                else
                {
                    _portraitView?.Bind(visuals, portraitImage, portraitRoot, transform as RectTransform, team);
                    _portraitView?.SetIdentity(unit.Id, unit.CharacterDefinitionId, displayAlive, team);
                    _portraitView?.SetVariant(MonsterVariantCatalog.Of(unit));
                    if (_portraitView == null || (!_portraitView.IsIdleLoopActive && !_portraitView.IsAwayFromHome))
                        _portraitView?.RecaptureHomeIfIdle();

                    // 角色已更换时强制刷立绘；演出中 / 冻结 idle 帧时保留当前贴图，避免体型跳动。
                    var preservePortraitSprite = !characterChanged
                        && _portraitView != null
                        && (_portraitView.IsAnimating
                            || _portraitView.IsAwayFromHome
                            || _portraitView.IsIdleLoopActive
                            || _portraitView.IsDeadDisplay
                            || _portraitView.ShouldHoldDisplaySprite
                            || (_session != null && _session.PresentationLocked));

                    if (!preservePortraitSprite)
                    {
                        sprite = visuals != null
                            ? visuals.GetPortrait(unit.CharacterDefinitionId)
                            : null;
                        portraitImage.sprite = sprite;
                        portraitImage.preserveAspect = true;
                        portraitImage.enabled = sprite != null;
                        if (characterChanged && displayAlive)
                            _portraitView?.StopIdleLoop();
                    }

                    ApplyPortraitColor(unit);
                }
            }

            ApplyTargetVisuals();

            ApplyInteractionBounds(
                _portraitView != null && _portraitView.IsIdleLoopActive && unit != null
                    ? visuals?.GetPortrait(unit.CharacterDefinitionId)
                    : sprite ?? portraitImage?.sprite);

            ApplyFootStatusLayout();

            if (bodyText != null)
            {
                var traitFootnote = unit != null && team == TeamSide.Enemy
                    ? CombatantDisplayHelper.GetTraitFootnote(unit, presentation)
                    : "";

                if (!string.IsNullOrEmpty(traitFootnote))
                {
                    bodyText.text = traitFootnote;
                    bodyText.fontSize = Mathf.Max(bodyText.fontSize, 14);
                    bodyText.color = new Color(1f, 0.48f, 0.38f);
                    bodyText.alignment = TextAnchor.MiddleCenter;
                    bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
                    EnsureOutline(bodyText, new Color(0f, 0f, 0f, 0.9f));
                    bodyText.gameObject.SetActive(true);
                }
                else
                {
                    bodyText.text = "";
                    bodyText.gameObject.SetActive(false);
                }
            }

            if (nameText != null)
            {
                nameText.text = unit == null ? "" : BattleUiFormatters.FormatCombatantDisambiguatedName(state, unit);
                _nameColor ??= nameText.color;
                var variant = MonsterVariantCatalog.Of(unit);
                nameText.color = variant == MonsterVariant.None
                    ? _nameColor.Value
                    : MonsterVariantMaterials.NameColor(variant);
            }

            if (statsRow == null)
                statsRow = GetComponentInChildren<UnitStatsRowView>(true);
            if (statsRow != null)
            {
                statsRow.gameObject.SetActive(unit != null);
                if (unit != null)
                    statsRow.Refresh(unit, uiIcons, hpOnly: true, hpOverride, maxHpOverride, blockOverride, ironWallPending);
            }

            if (presentation != null && unit != null)
                _footStatusIcons?.Refresh(presentation.GetFootStatuses(unit.Id), uiIcons);
            else
                _footStatusIcons?.Refresh(unit, uiIcons, state);
            _portraitView?.SetDamageFloaterAbovePortrait();

            _showExpBar = showExpBar;

            if (selectButton != null)
            {
                var hasUnit = unit != null;
                selectButton.gameObject.SetActive(hasUnit);
                selectButton.interactable = hasUnit && (!_targetMode || _isValidTarget);
            }

            var xp = unit?.Xp ?? 0;
            ResolveExpeditionDetailContextFromSession(session, unit, out var expeditionMember, out var runRelics);
            var expeditionConfig = session?.IsExpeditionMode == true ? session.Expedition?.Config : null;

            if (!allowHoverDetail)
            {
                _detailPopup?.Refresh(unit, uiIcons, showExpBar, xp, expeditionMember, runRelics, presentation, expeditionConfig, state);
                _detailPopup?.SetVisible(false);
            }
            else if (!_hovered)
            {
                _detailPopup?.Refresh(unit, uiIcons, showExpBar, xp, expeditionMember, runRelics, presentation, expeditionConfig, state);
                _detailPopup?.SetVisible(false);
            }
            else if (!_targetMode || !_isValidTarget)
            {
                _detailPopup?.Refresh(unit, uiIcons, showExpBar, xp, expeditionMember, runRelics, presentation, expeditionConfig, state);
                _detailPopup?.SetVisible(unit != null);
            }
            else
            {
                _detailPopup?.SetVisible(false);
            }

            SyncHoverWithPointer();
        }

        void SyncHoverWithPointer()
        {
            if (!_hovered)
            {
                _hoverLeftAt = -1f;
                return;
            }

            var over = _portraitHit != null
                && UiPointerUtility.IsOverRectTransform(_portraitHit, UiPointerUtility.GetEventCamera(_portraitHit));
            if (over)
            {
                _hoverLeftAt = -1f;
                return;
            }

            if (_hoverLeftAt < 0f)
                _hoverLeftAt = Time.unscaledTime;

            if (Time.unscaledTime - _hoverLeftAt >= HoverStaleHideSeconds)
                OnPortraitPointerExit();
        }

        void AlignStatusBelowPortrait()
        {
            var footRoot = transform.Find("FootStatusRoot") as RectTransform;
            if (footRoot == null)
                return;

            var hitRect = _portraitHit != null ? _portraitHit : portraitRoot;
            if (hitRect == null)
                return;

            var corners = new Vector3[4];
            hitRect.GetWorldCorners(corners);
            var footWorld = new Vector3(
                (corners[0].x + corners[2].x) * 0.5f,
                corners[0].y,
                corners[0].z);
            if(team==TeamSide.Player&&portraitRoot!=null)
                footWorld=PlayerPortraitLayout.GroundWorldPosition(portraitRoot,_currentVisuals);

            var slotRt = transform as RectTransform;
            if (slotRt == null)
                return;

            var canvas = slotRt.GetComponentInParent<Canvas>();
            var cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    slotRt, footWorld, cam, out var localFoot))
                return;

            localFoot.y -= team==TeamSide.Player?PlayerFootHudDropPx:FootStatusDropPx;

            footRoot.anchorMin = new Vector2(0.5f, 0.5f);
            footRoot.anchorMax = new Vector2(0.5f, 0.5f);
            footRoot.pivot = new Vector2(0.5f, 0f);
            footRoot.anchoredPosition = localFoot;
            footRoot.localScale = Vector3.one;
        }

        void ApplyInteractionBounds(Sprite sprite)
        {
            if (portraitRoot == null || _portraitHit == null)
                return;

            UiSpriteBounds.FitJudgmentBox(
                portraitRoot,
                _portraitHit,
                sprite,
                JudgmentWidthScale,
                JudgmentHeightScale,
                JudgmentMaxWidthRatio,
                HitboxPadding);

            if(team==TeamSide.Player&&PlayerPortraitLayout.TryGetGeometry(portraitRoot,_currentVisuals,out var ground,out var bodyHeight))
            {
                PlayerPortraitLayout.Apply(portraitRoot,portraitImage,_currentVisuals,_currentUnit?.CharacterDefinitionId,portraitImage?.sprite);
                _portraitHit.sizeDelta=new Vector2(_portraitHit.sizeDelta.x,bodyHeight);
                _portraitHit.anchoredPosition=new Vector2(0,ground+bodyHeight*.5f-portraitRoot.rect.height*.5f);
            }

            var offsetX = 0f;
            var characterId = _currentUnit?.CharacterDefinitionId;
            if (characterId is "char_knight" or "char_warrior")
                offsetX = WarriorJudgmentOffsetX;
            _portraitHit.anchoredPosition = new Vector2(offsetX, team==TeamSide.Player?_portraitHit.anchoredPosition.y:0f);

            RefreshJudgmentGhostVisuals(_currentUnit);
        }

        void EnsureTargetOutlineLayer()
        {
            if (portraitRoot == null || portraitImage == null)
                return;

            if (_targetOutlineImage == null)
            {
                var existing = portraitRoot.Find(TargetOutlineLayerName);
                if (existing != null)
                    _targetOutlineImage = existing.GetComponent<Image>();
            }

            if (_targetOutlineImage == null)
            {
                var go = new GameObject(TargetOutlineLayerName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.transform.SetParent(portraitRoot, false);
                _targetOutlineImage = go.GetComponent<Image>();
                _targetOutlineImage.gameObject.SetActive(false);
            }

            // 不用 UI Outline（半透明叠影）；用不透明白剪影放大垫在立绘下
            var legacy = _targetOutlineImage.GetComponent<Outline>();
            if (legacy != null)
                Destroy(legacy);

            _targetOutlineImage.raycastTarget = false;
            _targetOutlineImage.color = TargetOutlineTint;
            var mat = GetWhiteSilhouetteMaterial();
            if (mat != null)
                _targetOutlineImage.material = mat;
        }

        static Material GetWhiteSilhouetteMaterial()
        {
            if (_whiteSilhouetteMaterial != null)
                return _whiteSilhouetteMaterial;

            // 优先用 Resources 里的材质（保证 shader 被引用打包）
            _whiteSilhouetteMaterial = Resources.Load<Material>("UI_GrimhandWhiteSilhouette");
            if (_whiteSilhouetteMaterial != null)
                return _whiteSilhouetteMaterial;

            var shader = Shader.Find(WhiteSilhouetteShaderName);
            if (shader == null)
            {
                Debug.LogWarning("[Grimhand] 找不到白剪影 Shader：" + WhiteSilhouetteShaderName);
                return null;
            }

            _whiteSilhouetteMaterial = new Material(shader)
            {
                name = "GrimhandWhiteSilhouette (Runtime)",
                hideFlags = HideFlags.HideAndDontSave
            };
            return _whiteSilhouetteMaterial;
        }

        void SyncTargetOutlineTransform()
        {
            if (_targetOutlineImage == null || portraitImage == null)
                return;

            var rt = _targetOutlineImage.rectTransform;
            var src = portraitImage.rectTransform;
            // Copy actual image geometry, including player foot-aligned layout.
            rt.anchorMin = src.anchorMin;
            rt.anchorMax = src.anchorMax;
            rt.pivot = src.pivot;
            rt.sizeDelta = src.sizeDelta;
            rt.anchoredPosition = src.anchoredPosition;
            rt.localRotation = Quaternion.identity;
            var flipX = src.localScale.x < 0f ? -1f : 1f;
            rt.localScale = new Vector3(flipX * TargetOutlineScaleMul, TargetOutlineScaleMul, 1f);

            _targetOutlineImage.sprite = portraitImage.sprite;
            _targetOutlineImage.preserveAspect = portraitImage.preserveAspect;
            _targetOutlineImage.type = Image.Type.Simple;
            var mat = GetWhiteSilhouetteMaterial();
            if (mat != null)
                _targetOutlineImage.material = mat;
            _targetOutlineImage.color = _targetMode && _isValidTarget
                ? TargetOutlineTint
                : CharacterIdentity.ColorOf(_currentUnit?.CharacterDefinitionId);

            // 灰白剪影在彩色立绘正下方
            var baseIdx = Mathf.Min(
                _targetOutlineImage.transform.GetSiblingIndex(),
                portraitImage.transform.GetSiblingIndex());
            _targetOutlineImage.transform.SetSiblingIndex(baseIdx);
            portraitImage.transform.SetSiblingIndex(baseIdx + 1);
        }

        void SyncTargetOutlineLayer()
        {
            EnsureTargetOutlineLayer();
            SyncTargetOutlineTransform();
        }

        bool ShowsOutline => _displayAlive && ((_targetMode && _isValidTarget) || _ownerHighlight);

        /// <summary>悬停手牌时，用角色色描边标出这张牌由谁打出。</summary>
        public void SetOwnerHighlight(bool on)
        {
            if (_ownerHighlight == on)
                return;

            _ownerHighlight = on;
            ApplyTargetVisuals();
        }


        void ApplyTargetVisuals()
        {
            var showTarget = ShowsOutline;

            if (targetHighlight != null)
                targetHighlight.gameObject.SetActive(false);

            if (showTarget)
            {
                SyncTargetOutlineLayer();
                if (_targetOutlineImage != null)
                    _targetOutlineImage.gameObject.SetActive(true);
            }
            else if (_targetOutlineImage != null)
            {
                _targetOutlineImage.gameObject.SetActive(false);
            }

            ApplyPortraitScale();
            ApplyPortraitColor(_currentUnit);
        }

        void ApplyPortraitColor(CombatantState unit)
        {
            if (portraitImage == null)
                return;

            if (unit == null)
                return;

            if (!_displayAlive)
                portraitImage.color = _portraitView != null ? _portraitView.DeadDisplayColor : DeadTint;
            else if (_hovered)
                portraitImage.color = HoverTint;
            else
                portraitImage.color = Color.white;
        }

        void OnPortraitPointerEnter()
        {
            if (_currentUnit == null || !_displayAlive)
                return;

            _hovered = true;
            _hoverLeftAt = -1f;
            ApplyTargetVisuals();
            if (_targetMode && _isValidTarget && _currentUnit != null)
                _hoverPreviewEnter?.Invoke(_currentUnit);
            else if (!_targetMode || !_isValidTarget)
            {
                ResolveExpeditionDetailContext(out var member, out var relics);
                _detailPopup?.Refresh(
                    _currentUnit,
                    _currentIcons,
                    _showExpBar,
                    _currentUnit.Xp,
                    member,
                    relics,
                    _presentation,
                    _session?.IsExpeditionMode == true ? _session.Expedition?.Config : null,
                    _session?.Engine?.State);
                _detailPopup?.SetVisible(true);
            }
        }

        void ResolveExpeditionDetailContext(out PartyMemberSnapshot member, out IReadOnlyList<string> relics) =>
            ResolveExpeditionDetailContextFromSession(_session, _currentUnit, out member, out relics);

        static void ResolveExpeditionDetailContextFromSession(
            BattleSession session,
            CombatantState unit,
            out PartyMemberSnapshot member,
            out IReadOnlyList<string> relics)
        {
            member = null;
            relics = null;
            if (session?.IsExpeditionMode != true || unit == null || unit.Team != TeamSide.Player)
                return;

            relics = session.Expedition.Run.Relics;
            foreach (var partyMember in session.Expedition.Run.Party)
            {
                if (partyMember.CharacterDefinitionId == unit.CharacterDefinitionId)
                {
                    member = partyMember;
                    break;
                }
            }
        }

        void OnPortraitPointerExit()
        {
            if (!_hovered)
                return;

            _hovered = false;
            _hoverLeftAt = -1f;
            ApplyTargetVisuals();
            if (_targetMode && _isValidTarget)
                _hoverPreviewExit?.Invoke();
            _detailPopup?.SetVisible(false);
        }

        CombatantState FindCombatant(BattleState state)
        {
            if (state == null)
                return null;

            CombatantState liveAlive = null;
            CombatantState liveDead = null;
            CombatantState trackedAlive = null;
            CombatantState trackedDead = null;

            foreach (var c in state.Combatants)
            {
                if (c == null || c.Team != team)
                    continue;

                // 演出锁定期：站位以快照为准，避免逻辑已换位时 Refresh 先瞬移再播动画。
                if (_presentation != null)
                {
                    if (!_presentation.IsTracked(c.Id))
                        continue;

                    if (!_presentation.TryGetSlot(c.Id, out var presentedSlot) || presentedSlot != formationSlot)
                        continue;

                    if (_presentation.IsAlive(c.Id))
                        trackedAlive ??= c;
                    else
                        trackedDead ??= c;
                    continue;
                }

                if (c.Slot != formationSlot)
                    continue;

                if (c.IsAlive)
                    liveAlive ??= c;
                else
                    liveDead ??= c;
            }

            if (_presentation != null)
                return trackedAlive ?? trackedDead;

            // 无快照但已锁演出：冻结本槽当前展示单位，防止逻辑换位后 Refresh 瞬移。
            if (_session != null
                && _session.PresentationLocked
                && !string.IsNullOrEmpty(_combatantId))
            {
                var frozen = state.GetCombatant(_combatantId);
                if (frozen != null && frozen.Team == team)
                    return frozen;
            }

            return liveAlive ?? liveDead;
        }
    }
}
