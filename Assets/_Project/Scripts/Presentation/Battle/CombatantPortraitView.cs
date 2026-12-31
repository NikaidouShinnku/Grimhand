using System.Collections;
using System.Collections.Generic;
using Grimhand.Battle.Model;
using Grimhand.Battle.Rules;
using Grimhand.Content;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    /// <summary>单个槽位的立绘动画：idle 循环、位移、pose、受击闪烁、飘字。</summary>
    [DisallowMultipleComponent]
    public sealed class CombatantPortraitView : MonoBehaviour
    {
        static readonly Color DeadTint = new(0.35f, 0.35f, 0.35f, 1f);
        static readonly Color HitFlashTint = new(1f, 0.55f, 0.55f, 1f);
        static readonly Color HealFlashTint = new(0.45f, 1f, 0.55f, 1f);

        const float MoveDuration = 0.2f;
        const float PoseHoldDuration = 0.6f;
        const float IdleFrameInterval = 0.13f;
        const float HitFlashDuration = 0.4f;
        const float WhiteFlashDuration = 0.07f;
        const float FloaterDuration = 0.95f;
        const float DeathDuration = 0.6f;
        const float DamageFloaterFontSize = 34f;
        /// <summary>飘字落在上半身：立绘中心往上这么多（占立绘高度）。再高会顶到行动条。</summary>
        const float FloaterBodyHeight = 0.10f;
        const float FloaterRise = 26f;
        const int FloaterSortOrder = BattleActionFocusOverlayLayer.SortOrder + 1;
        const float ActionEffectDuration = 0.4f;
        const float ActionEffectAlpha = 0.6f;
        [SerializeField] RectTransform portraitRoot;
        [SerializeField] Image portraitImage;

        CharacterVisualCatalogSO _visuals;
        RectTransform _damageFloaterAnchor;
        Image _actionEffectImage;
        string _characterDefinitionId;
        TeamSide _team;
        Sprite _referenceSprite;
        Vector3 _homeWorldPosition;
        bool _homeCaptured;
        bool _isDead;
        bool _isAnimating;
        bool _awayFromHome;
        bool _idleLoopActive;
        /// <summary>停 idle 后保持当前帧，避免 Refresh 刷回 IdlePortrait 导致体型跳动。</summary>
        bool _holdDisplaySprite;
        bool _poseFlipX;
        Transform _actionFocusOriginalParent;
        int _actionFocusOriginalSiblingIndex;
        bool _actionFocusMounted;
        Coroutine _idleRoutine;
        Coroutine _flashRoutine;
        Coroutine _damageHideRoutine;
        Text _damageFloater;
        Outline _floaterOutline;
        Outline _floaterHalo;
        PortraitImpactEffect _impact;
        static Material _whiteFlashMaterial;
        Material _variantMaterial;
        float _floaterPunch = 1f;

        public bool IsAnimating => _isAnimating;
        public bool IsAwayFromHome => _awayFromHome;
        public bool IsIdleLoopActive => _idleLoopActive;
        public bool IsDeadDisplay => _isDead;
        public bool ShouldHoldDisplaySprite => _holdDisplaySprite;
        public string CombatantId { get; private set; }

        public Vector3 HomeWorldPosition
        {
            get
            {
                CaptureHomeIfNeeded();
                return _homeWorldPosition;
            }
        }

        public Vector3 CurrentWorldPosition =>
            portraitRoot != null ? portraitRoot.position : transform.position;

        public Image PortraitImage => portraitImage;
        public RectTransform PortraitRootRect => portraitRoot;

        public void Bind(
            CharacterVisualCatalogSO visuals,
            Image portrait,
            RectTransform root,
            RectTransform damageFloaterAnchor = null,
            TeamSide team = TeamSide.Player)
        {
            _visuals = visuals;
            portraitImage = portrait;
            portraitRoot = root;
            _damageFloaterAnchor = damageFloaterAnchor != null ? damageFloaterAnchor : transform as RectTransform;
            _team = team;
            EnsureDamageFloater();
            CaptureHomeIfNeeded();
            EnsureImpact();
        }

        void EnsureImpact()
        {
            if (portraitImage == null || _impact != null && _impact.gameObject == portraitImage.gameObject)
                return;

            _impact = portraitImage.GetComponent<PortraitImpactEffect>()
                      ?? portraitImage.gameObject.AddComponent<PortraitImpactEffect>();
        }

        /// <summary>攻击出手瞬间向对面冲一下。</summary>
        public void PlayLunge()
        {
            EnsureImpact();
            _impact?.Lunge(_team == TeamSide.Player ? 1f : -1f, 54f);
        }

        /// <summary>受击冲击：越疼抖得越狠，碎屑越多。</summary>
        void PlayImpact(int damage, bool blocked)
        {
            EnsureImpact();
            var strength = blocked ? 5f : Mathf.Clamp(6f + damage * 0.35f, 7f, 20f);
            _impact?.Hit(strength, _team == TeamSide.Player ? -1f : 1f);
            BattleHitBurst.Spawn(
                portraitRoot,
                Vector2.zero,
                blocked ? new Color(0.45f, 0.75f, 1f) : new Color(0.88f, 0.12f, 0.12f),
                blocked ? 8 : Mathf.Clamp(8 + damage / 3, 8, 22),
                rising: false);
        }

        /// <summary>没有专门倒地图的小怪：尸体淡出，不留一个发灰的站姿。</summary>
        bool HasDeathArt()
        {
            if (_visuals == null)
                return true;

            var death = _visuals.GetPoseSprite(_characterDefinitionId, PortraitPoseKind.Death);
            return death != null && death != _visuals.GetPortrait(_characterDefinitionId);
        }

        /// <summary>死亡后的显示颜色；没有倒地图的小怪为全透明。</summary>
        public Color DeadDisplayColor => DeadColor();

        Color DeadColor()
        {
            var color = DeadTint;
            if (_team == TeamSide.Enemy && !HasDeathArt())
                color.a = 0f;
            return color;
        }

        public void SetIdentity(string combatantId, string characterDefinitionId, bool isAlive, TeamSide team)
        {
            var characterChanged = _characterDefinitionId != characterDefinitionId
                                   || CombatantId != combatantId;

            CombatantId = combatantId;
            _characterDefinitionId = characterDefinitionId;
            _team = team;
            RefreshReferenceSprite();

            // 换角/新开局时必须打断上一局残留演出，否则会一直保留旧立绘。
            if (characterChanged)
                ResetInterruptedPresentationState();

            if (isAlive)
            {
                if (_isDead || characterChanged)
                {
                    _isDead = false;
                    if (!_isAnimating && !_idleLoopActive)
                        ApplyIdleStill();
                }
            }
            else if (!_isDead)
            {
                _isDead = true;
                ShowDeathPoseImmediate();
            }
        }

        /// <summary>怪物变种的上色；普通单位传 None 恢复原色。</summary>
        public void SetVariant(MonsterVariant variant)
        {
            var material = MonsterVariantMaterials.Get(
                variant, _visuals != null ? _visuals.GetPortrait(_characterDefinitionId) : null);
            if (_variantMaterial == material)
                return;

            _variantMaterial = material;
            if (portraitImage != null)
                portraitImage.material = material;
        }

        /// <summary>
        /// 放弃远征 / 隐藏战斗 UI 时协程会被掐断，必须同步清掉演出 flag，
        /// 否则 IsAnimating/IsAwayFromHome 会永久为 true，立绘与 idle 卡死在旧角色。
        /// </summary>
        public void ResetInterruptedPresentationState()
        {
            _impact?.ResetMotion();
            if (portraitImage != null)
                portraitImage.material = _variantMaterial;
            if (_idleRoutine != null)
            {
                StopCoroutine(_idleRoutine);
                _idleRoutine = null;
            }

            if (_flashRoutine != null)
            {
                StopCoroutine(_flashRoutine);
                _flashRoutine = null;
            }

            if (_damageHideRoutine != null)
            {
                StopCoroutine(_damageHideRoutine);
                _damageHideRoutine = null;
            }

            _idleLoopActive = false;
            _isAnimating = false;
            _awayFromHome = false;
            _holdDisplaySprite = false;
            _poseFlipX = false;
            ClearActionFocusLayer();
            RestoreHomePosition();
            SetPortraitVisible(true);
            if (_damageFloater != null)
                _damageFloater.gameObject.SetActive(false);
        }

        void OnDisable()
        {
            ResetInterruptedPresentationState();
        }

        void OnEnable()
        {
            if (!_actionFocusMounted)
                return;

            ClearActionFocusLayer();
            RestoreHomePosition();
        }

        public void BeginPlanningIdle()
        {
            if (_isDead || _isAnimating || portraitImage == null || _visuals == null)
                return;

            // 槽位在战斗结束/领奖等阶段会被禁用，此时启动协程会抛
            // "Coroutine couldn't be started because the game object is inactive!"。
            if (!gameObject.activeInHierarchy)
                return;

            _holdDisplaySprite = false;
            RestoreHomePosition();

            var frames = _visuals.GetIdleAnimationFrames(_characterDefinitionId);
            if (frames.Count <= 1)
            {
                StopIdleLoop();
                _holdDisplaySprite = false;
                ApplyIdleStill();
                return;
            }

            if (_idleLoopActive && _idleRoutine != null)
                return;

            StopIdleLoop();
            _holdDisplaySprite = false;
            _idleRoutine = StartCoroutine(IdleLoop(frames));
        }

        public void StopIdleLoop()
        {
            _idleLoopActive = false;
            if (_idleRoutine != null)
            {
                StopCoroutine(_idleRoutine);
                _idleRoutine = null;
            }

            // 停在当前帧并挂起，禁止 Refresh 刷回 IdlePortrait（Tight/留白不同会突然「大一圈」）。
            if (!_isDead && portraitImage != null && portraitImage.sprite != null)
                _holdDisplaySprite = true;
        }

        public IEnumerator MoveToCenter(Vector3 centerWorld)
        {
            if (portraitRoot == null)
                yield break;

            _isAnimating = true;
            _awayFromHome = true;
            StopIdleLoop();
            CaptureHomeIfNeeded();
            PromoteActionFocusLayer();

            // 仅 X 轴移到战场中央，Y 保持与站位时相同水平线。
            var target = new Vector3(centerWorld.x, _homeWorldPosition.y, _homeWorldPosition.z);
            yield return TweenWorldPosition(portraitRoot, target, MoveDuration);
        }

        /// <summary>平移到指定世界坐标（换位等）；保留已捕获的 home，便于结束后归位。</summary>
        public IEnumerator MoveToWorldPosition(Vector3 worldPos)
        {
            if (portraitRoot == null)
                yield break;

            _isAnimating = true;
            _awayFromHome = true;
            StopIdleLoop();
            CaptureHomeIfNeeded();
            yield return TweenWorldPosition(portraitRoot, worldPos, MoveDuration);
        }

        public void SetPortraitVisible(bool visible)
        {
            if (portraitImage != null)
                portraitImage.enabled = visible;
        }

        public void SnapToHomeImmediate()
        {
            if (portraitRoot == null)
                return;

            ClearActionFocusLayer();
            RestoreHomePosition();
            _awayFromHome = false;
            _isAnimating = false;
            if (!_isDead)
                ApplyIdleStill();
        }

        public void ShowPose(PortraitPoseKind pose)
        {
            StopIdleLoop();
            EnsurePortraitImageStable();
            SetPoseSprite(pose);
        }

        public IEnumerator HoldPose(float duration)
        {
            if (duration <= 0f)
                yield break;

            yield return BattlePresentationSpeed.Wait(duration);
        }

        public IEnumerator MoveToCenterAndPose(Vector3 centerWorld, PortraitPoseKind pose)
        {
            yield return MoveToCenter(centerWorld);
            ShowPose(pose);
            yield return HoldPose(PoseHoldDuration);
        }

        public IEnumerator PlayInPlacePose(PortraitPoseKind pose, float duration)
        {
            if (portraitImage == null)
                yield break;

            _isAnimating = true;
            StopIdleLoop();
            if (!_awayFromHome)
                RestoreHomePosition();
            EnsurePortraitImageStable();
            SetPoseSprite(pose);
            yield return BattlePresentationSpeed.Wait(duration);
            _isAnimating = false;
            if (!_isDead)
                ApplyIdleStill();
        }

        public IEnumerator ReturnHome()
        {
            if (portraitRoot == null)
                yield break;

            if (!_homeCaptured)
            {
                CaptureHomeIfNeeded();
                if (!_homeCaptured)
                {
                    ClearActionFocusLayer();
                    _awayFromHome = false;
                    _isAnimating = false;
                    yield break;
                }
            }

            _isAnimating = true;
            var dist = Vector3.Distance(portraitRoot.position, _homeWorldPosition);
            if (dist > 0.01f)
                yield return TweenWorldPosition(portraitRoot, _homeWorldPosition, MoveDuration);

            RestoreHomePosition();
            ClearActionFocusLayer();
            _awayFromHome = false;
            _isAnimating = false;
            if (!_isDead)
                ApplyIdleStill();
        }

        public bool IsAtHomePosition() =>
            portraitRoot != null
            && _homeCaptured
            && Vector3.Distance(portraitRoot.position, _homeWorldPosition) <= 0.01f;

        public void RecaptureHomePosition()
        {
            if (portraitRoot == null)
                return;

            _homeWorldPosition = portraitRoot.position;
            _homeCaptured = true;
        }

        public void RestoreHomePosition()
        {
            if (!_homeCaptured || portraitRoot == null)
                return;

            portraitRoot.position = _homeWorldPosition;
        }

        public void ForceSettleHome()
        {
            if (!_awayFromHome || portraitRoot == null)
            {
                ClearActionFocusLayer();
                return;
            }

            if (Vector3.Distance(portraitRoot.position, _homeWorldPosition) > 0.01f)
                return;

            RestoreHomePosition();
            ClearActionFocusLayer();
            _awayFromHome = false;
            _isAnimating = false;
            if (!_isDead)
                ApplyIdleStill();
        }

        public void RecaptureHomeIfIdle()
        {
            if (_isAnimating || _idleLoopActive || _awayFromHome || portraitRoot == null)
                return;

            _homeWorldPosition = portraitRoot.position;
            _homeCaptured = true;
        }

        public void ShowHpDamageNumber(int damage)
        {
            if (damage > 0)
                ShowDamageNumber(damage);
        }

        public IEnumerator PlayHitReaction(int damage, bool useHitPose, bool retainPoseAfter = false)
        {
            if (_isDead || portraitImage == null)
                yield break;

            _isAnimating = true;
            EnsurePortraitImageStable();
            if (useHitPose)
                SetPoseSprite(PortraitPoseKind.Hit, faceCenter: true);

            if (damage > 0)
            {
                ShowDamageNumber(damage);
                PlayImpact(damage, blocked: false);
            }

            yield return FlashPortrait(HitFlashDuration);

            _isAnimating = false;
            if (!_isDead && !retainPoseAfter)
                ApplyIdleStill();
        }

        public IEnumerator PlayDamageFlashOnly()
        {
            if (_isDead || portraitImage == null)
                yield break;

            _isAnimating = true;
            yield return FlashPortrait(HitFlashDuration);
            _isAnimating = false;
        }

        public void ShowBlockAbsorbedNumber(int blocked)
        {
            if (blocked <= 0)
                return;

            ShowBlockAbsorbed(blocked);
            PlayImpact(blocked, blocked: true);
        }

        public void ShowHealNumber(int amount)
        {
            if (amount <= 0)
                return;

            ShowHeal(amount);
            BattleHitBurst.Spawn(portraitRoot, new Vector2(0f, -20f), new Color(0.35f, 0.95f, 0.45f), 10, rising: true);
        }

        public void ShowDodgeNumber()
        {
            ShowDodge();
        }

        public IEnumerator PlayHealFlash(float duration = 0.55f)
        {
            if (_isDead || portraitImage == null)
                yield break;

            _isAnimating = true;
            duration = BattlePresentationSpeed.ScaleDuration(duration);
            var elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.PingPong(elapsed * 3f, 1f);
                portraitImage.color = Color.Lerp(_isDead ? DeadColor() : Color.white, HealFlashTint, t * 0.65f);
                yield return null;
            }

            portraitImage.color = _isDead ? DeadColor() : Color.white;
            _isAnimating = false;
        }

        public IEnumerator PlayOverlayEffect(Sprite sprite, float duration = ActionEffectDuration)
        {
            if (sprite == null)
                yield break;

            HideActionEffectImmediate();

            EnsureActionEffectImage();
            if (_actionEffectImage == null)
                yield break;

            _actionEffectImage.sprite = sprite;
            _actionEffectImage.preserveAspect = true;
            _actionEffectImage.color = new Color(1f, 1f, 1f, ActionEffectAlpha);
            _actionEffectImage.gameObject.SetActive(true);
            _actionEffectImage.transform.SetAsLastSibling();

            yield return BattlePresentationSpeed.Wait(duration);
            HideActionEffectImmediate();
        }

        public IEnumerator PlayBlockedReaction(int blockedAmount = 0)
        {
            if (_isDead)
                yield break;

            _isAnimating = true;
            yield return FlashPortrait(HitFlashDuration);
            _isAnimating = false;
        }

        public IEnumerator PlayParryCounterAttack(float duration, Vector3? duelCenter = null)
        {
            if (_isDead || portraitImage == null || duration <= 0f)
                yield break;

            _isAnimating = true;
            if (duelCenter.HasValue)
            {
                if (_awayFromHome)
                    yield return ReturnHome();
                yield return MoveToCenter(duelCenter.Value);
            }
            else if (!_awayFromHome)
            {
                RestoreHomePosition();
            }

            EnsurePortraitImageStable();
            SetPoseSprite(PortraitPoseKind.Attack);
            yield return BattlePresentationSpeed.Wait(duration);
            _isAnimating = false;
            if (!_isDead && _awayFromHome)
                yield return ReturnHome();
            else if (!_isDead && !_awayFromHome)
                ApplyIdleStill();
        }

        public IEnumerator PlayDeathSequence()
        {
            if (portraitImage == null)
                yield break;

            _isAnimating = true;
            _isDead = true;
            _awayFromHome = false;
            StopIdleLoop();
            ClearActionFocusLayer();
            RestoreHomePosition();
            EnsurePortraitImageStable();
            EnsureImpact();
            var hasDeathArt = HasDeathArt();
            PlayImpact(30, blocked: false);
            yield return WhiteFlash();

            SetPoseSprite(PortraitPoseKind.Death);
            var duration = BattlePresentationSpeed.ScaleDuration(DeathDuration);
            var from = Color.white;
            var to = DeadColor();
            var elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(elapsed / duration);
                portraitImage.color = Color.Lerp(from, to, t);
                if (!hasDeathArt)
                    _impact?.SetCollapse(t * t);
                yield return null;
            }

            portraitImage.color = to;
            _impact?.ResetMotion();
            _isAnimating = false;
        }

        IEnumerator WhiteFlash()
        {
            if (_whiteFlashMaterial == null)
                _whiteFlashMaterial = Resources.Load<Material>("UI_GrimhandWhiteSilhouette");
            if (_whiteFlashMaterial == null || portraitImage == null)
                yield break;

            portraitImage.material = _whiteFlashMaterial;
            yield return BattlePresentationSpeed.Wait(WhiteFlashDuration);
            if (portraitImage != null && portraitImage.material == _whiteFlashMaterial)
                portraitImage.material = _variantMaterial;
        }

        void ShowDeathPoseImmediate()
        {
            StopIdleLoop();
            ClearActionFocusLayer();
            RestoreHomePosition();
            EnsurePortraitImageStable();
            SetPoseSprite(PortraitPoseKind.Death);
            if (portraitImage != null)
                portraitImage.color = DeadColor();
        }

        void ApplyIdleStill()
        {
            if (portraitImage == null || _visuals == null || _isDead)
                return;

            _holdDisplaySprite = false;
            _poseFlipX = false;
            // 有 idle 动画时用同一套帧做静止，避免与 IdlePortrait 画布/裁切不一致导致体型跳动
            var frames = _visuals.GetIdleAnimationFrames(_characterDefinitionId);
            var sprite = frames.Count > 0
                ? frames[0]
                : _visuals.GetPortrait(_characterDefinitionId);
            ApplyPortraitSprite(sprite);
            portraitImage.color = Color.white;
        }

        void SetPoseSprite(PortraitPoseKind pose, bool faceCenter = false)
        {
            if (portraitImage == null || _visuals == null)
                return;

            // 玩家朝右、敌人朝左由原画决定，受击等 pose 也不再水平翻转
            _poseFlipX = false;
            ApplyPortraitSprite(_visuals.GetPoseSprite(_characterDefinitionId, pose));
            portraitImage.color = _isDead ? DeadColor() : Color.white;
        }

        void RefreshReferenceSprite()
        {
            _referenceSprite = _visuals != null
                ? _visuals.GetPortraitReference(_characterDefinitionId)
                : null;
        }

        void ApplyPortraitSprite(Sprite sprite)
        {
            if (portraitImage == null)
                return;

            EnsurePortraitImageStable();
            portraitImage.sprite = sprite;
            ApplySpriteFitScale(sprite);
        }

        void ApplySpriteFitScale(Sprite sprite)
        {
            if (portraitImage == null)
                return;

            EnsurePortraitImageStable();
            var flipX = _poseFlipX ? -1f : 1f;
            portraitImage.rectTransform.localScale = new Vector3(flipX, 1f, 1f);
        }

        void EnsurePortraitImageStable()
        {
            if (portraitImage == null)
                return;

            portraitImage.preserveAspect = true;
            var rt = portraitImage.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.anchoredPosition = Vector2.zero;
            if(_team==TeamSide.Player)
                PlayerPortraitLayout.Apply(portraitRoot,portraitImage,_visuals,_characterDefinitionId,portraitImage.sprite);
        }

        IEnumerator IdleLoop(IReadOnlyList<Sprite> frames)
        {
            _idleLoopActive = true;
            RestoreHomePosition();
            EnsurePortraitImageStable();

            var index = 0;
            while (_idleLoopActive && !_isDead && !_isAnimating)
            {
                ApplyPortraitSprite(frames[index]);
                portraitImage.color = Color.white;
                index = (index + 1) % frames.Count;
                yield return new WaitForSeconds(IdleFrameInterval);
            }

            _idleRoutine = null;
        }

        IEnumerator FlashPortrait(float duration)
        {
            if (portraitImage == null || _isDead)
                yield break;

            if (_flashRoutine != null)
                StopCoroutine(_flashRoutine);

            yield return WhiteFlash();
            duration = BattlePresentationSpeed.ScaleDuration(duration);
            var elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                var t = 1f - Mathf.Clamp01(elapsed / duration);
                portraitImage.color = Color.Lerp(_isDead ? DeadColor() : Color.white, HitFlashTint, t);
                yield return null;
            }

            portraitImage.color = _isDead ? DeadColor() : Color.white;
            _flashRoutine = null;
        }

        IEnumerator TweenWorldPosition(RectTransform rt, Vector3 targetWorld, float duration)
        {
            duration = BattlePresentationSpeed.ScaleDuration(duration);
            var start = rt.position;
            var elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
                rt.position = Vector3.Lerp(start, targetWorld, t);
                yield return null;
            }

            rt.position = targetWorld;
        }

        public void SetDamageFloaterBelow(RectTransform statsRow)
        {
            EnsureDamageFloater();
            if (_damageFloater == null || statsRow == null)
                return;

            var rt = _damageFloater.rectTransform;
            rt.SetParent(statsRow, false);
            rt.SetAsLastSibling();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -10f);
            rt.sizeDelta = new Vector2(140f, 44f);
        }

        /// <summary>掉血/掉盾飘字：落在立绘上半身，不进上方行动条的范围。</summary>
        public void SetDamageFloaterOnBody()
        {
            EnsureDamageFloater();
            if (_damageFloater == null)
                return;

            var parent = portraitRoot != null ? portraitRoot : transform as RectTransform;
            if (parent == null)
                return;

            var rt = _damageFloater.rectTransform;
            rt.SetParent(parent, false);
            rt.SetAsLastSibling();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(200f, 48f);
            rt.anchoredPosition = FloaterHome(parent);
        }

        Vector2 FloaterHome(RectTransform parent) => new(0f, ResolveSpriteTopLocalY(parent) * 2f * FloaterBodyHeight);

        /// <summary>立绘 Image 在 portraitRoot 内 letterbox 后的可视顶边（相对根中心）。</summary>
        float ResolveSpriteTopLocalY(RectTransform parent)
        {
            if (parent == null)
                return 40f;

            var rect = parent.rect;
            if (rect.height <= 1f)
                return 40f;

            var sprite = portraitImage != null ? portraitImage.sprite : _referenceSprite;
            if (sprite == null || sprite.rect.height <= 0f || sprite.rect.width <= 0f)
                return rect.height * 0.5f;

            var spriteAspect = sprite.rect.width / sprite.rect.height;
            var rectAspect = rect.width / Mathf.Max(1f, rect.height);
            float visualHeight;
            if (spriteAspect > rectAspect)
                visualHeight = rect.width / spriteAspect;
            else
                visualHeight = rect.height;

            return visualHeight * 0.5f;
        }

        void CaptureHomeIfNeeded()
        {
            if (_homeCaptured || portraitRoot == null)
                return;

            _homeWorldPosition = portraitRoot.position;
            _homeCaptured = true;
        }

        /// <summary>
        /// 居中出牌时把 PortraitRoot 挂到战斗级抬层 Canvas，压过 HudChrome。
        /// 禁止在槽位上挂嵌套 Canvas：portraitRoot 有 2x+ 缩放时会体型暴涨。
        /// </summary>
        void PromoteActionFocusLayer()
        {
            if (portraitRoot == null || _actionFocusMounted)
                return;

            var battleRoot = BattleActionFocusOverlayLayer.FindBattleScreenRoot(transform);
            var layer = BattleActionFocusOverlayLayer.GetOrCreate(battleRoot);
            if (layer == null)
            {
                transform.SetAsLastSibling();
                return;
            }

            _actionFocusOriginalParent = portraitRoot.parent;
            _actionFocusOriginalSiblingIndex = portraitRoot.GetSiblingIndex();
            portraitRoot.SetParent(layer, worldPositionStays: true);
            portraitRoot.SetAsLastSibling();
            layer.SetAsLastSibling();
            _actionFocusMounted = true;
        }

        void ClearActionFocusLayer()
        {
            if (!_actionFocusMounted || portraitRoot == null)
            {
                _actionFocusMounted = false;
                _actionFocusOriginalParent = null;
                return;
            }

            // 停用过程中不能改父物体，留到重新启用时归位。
            if (!portraitRoot.gameObject.activeInHierarchy || !gameObject.activeInHierarchy)
                return;

            if (_actionFocusOriginalParent != null)
            {
                portraitRoot.SetParent(_actionFocusOriginalParent, worldPositionStays: true);
                var max = _actionFocusOriginalParent.childCount - 1;
                var index = Mathf.Clamp(_actionFocusOriginalSiblingIndex, 0, Mathf.Max(0, max));
                portraitRoot.SetSiblingIndex(index);
            }

            _actionFocusOriginalParent = null;
            _actionFocusOriginalSiblingIndex = 0;
            _actionFocusMounted = false;
        }

        void EnsureDamageFloater()
        {
            if (_damageFloater != null)
            {
                // 已存在时同步最新字号与锚点（热重载/旧实例）
                _damageFloater.fontSize = (int)DamageFloaterFontSize;
                return;
            }

            var anchor = portraitRoot != null
                ? portraitRoot
                : (_damageFloaterAnchor != null ? _damageFloaterAnchor : transform as RectTransform);
            if (anchor == null)
                return;

            var go = new GameObject("DamageFloater", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(anchor, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = FloaterHome(anchor);
            rt.sizeDelta = new Vector2(200f, 48f);

            _damageFloater = go.GetComponent<Text>();
            _damageFloater.font = Grimhand.Presentation.UiFonts.Body;
            _damageFloater.fontSize = (int)DamageFloaterFontSize;
            _damageFloater.fontStyle = FontStyle.Bold;
            _damageFloater.alignment = TextAnchor.MiddleCenter;
            _damageFloater.horizontalOverflow = HorizontalWrapMode.Overflow;
            _damageFloater.verticalOverflow = VerticalWrapMode.Overflow;
            _damageFloater.raycastTarget = false;
            _damageFloater.gameObject.SetActive(false);

            // 两层描边：里层同色系深色，外层近黑，压在皮肤、火光上都看得清
            _floaterOutline = go.AddComponent<Outline>();
            _floaterOutline.effectDistance = new Vector2(1.6f, -1.6f);
            _floaterHalo = go.AddComponent<Outline>();
            _floaterHalo.effectColor = new Color(0.05f, 0.02f, 0.03f, 0.85f);
            _floaterHalo.effectDistance = new Vector2(1.4f, -1.4f);
        }

        void StyleFloater(Color fill, Color edge)
        {
            _damageFloater.color = fill;
            if (_floaterOutline != null)
                _floaterOutline.effectColor = edge;
        }

        /// <summary>飘字自成一层，旁边的立绘和特效都压不住它。</summary>
        void LiftFloater()
        {
            var canvas = _damageFloater.GetComponent<Canvas>();
            if (canvas == null)
                canvas = _damageFloater.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = FloaterSortOrder;
        }

        void EnsureActionEffectImage()
        {
            if (_actionEffectImage != null)
                return;

            var parent = portraitRoot != null ? portraitRoot : transform as RectTransform;
            if (parent == null)
                return;

            var go = new GameObject("ActionEffect", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(160f, 160f);

            _actionEffectImage = go.GetComponent<Image>();
            _actionEffectImage.raycastTarget = false;
            _actionEffectImage.gameObject.SetActive(false);
        }

        void HideActionEffectImmediate()
        {
            if (_actionEffectImage == null)
                return;

            _actionEffectImage.gameObject.SetActive(false);
            _actionEffectImage.sprite = null;
        }

        void ShowDamageNumber(int damage)
        {
            if (_damageFloater == null)
                return;

            StyleFloater(new Color(1f, 0.90f, 0.72f, 1f), new Color(0.72f, 0.06f, 0.06f, 1f));
            _damageFloater.text = $"-{damage}";
            _floaterPunch = Mathf.Clamp(1.25f + damage * 0.015f, 1.3f, 2f);
            _damageFloater.gameObject.SetActive(true);
            if (!isActiveAndEnabled || !gameObject.activeInHierarchy)
                return;

            if (_damageHideRoutine != null)
                StopCoroutine(_damageHideRoutine);
            _damageHideRoutine = StartCoroutine(HideDamageFloaterAfterDelay());
        }

        void ShowBlockAbsorbed(int blocked)
        {
            if (_damageFloater == null)
                return;

            StyleFloater(new Color(0.86f, 0.95f, 1f, 1f), new Color(0.10f, 0.32f, 0.62f, 1f));
            _damageFloater.text = $"护甲 -{blocked}";
            _floaterPunch = 1.25f;
            _damageFloater.gameObject.SetActive(true);
            if (!isActiveAndEnabled || !gameObject.activeInHierarchy)
                return;

            if (_damageHideRoutine != null)
                StopCoroutine(_damageHideRoutine);
            _damageHideRoutine = StartCoroutine(HideDamageFloaterAfterDelay());
        }

        void ShowHeal(int amount)
        {
            if (_damageFloater == null)
                return;

            StyleFloater(new Color(0.86f, 1f, 0.80f, 1f), new Color(0.10f, 0.46f, 0.16f, 1f));
            _damageFloater.text = $"+{amount}";
            _floaterPunch = 1.35f;
            _damageFloater.gameObject.SetActive(true);
            if (!isActiveAndEnabled || !gameObject.activeInHierarchy)
                return;

            if (_damageHideRoutine != null)
                StopCoroutine(_damageHideRoutine);
            _damageHideRoutine = StartCoroutine(HideDamageFloaterAfterDelay());
        }

        void ShowDodge()
        {
            if (_damageFloater == null)
                return;

            StyleFloater(new Color(1f, 0.96f, 0.72f, 1f), new Color(0.56f, 0.38f, 0.04f, 1f));
            _floaterPunch = 1.25f;
            _damageFloater.text = "闪避！";
            _damageFloater.gameObject.SetActive(true);
            if (!isActiveAndEnabled || !gameObject.activeInHierarchy)
                return;

            if (_damageHideRoutine != null)
                StopCoroutine(_damageHideRoutine);
            _damageHideRoutine = StartCoroutine(HideDamageFloaterAfterDelay());
        }

        IEnumerator HideDamageFloaterAfterDelay()
        {
            // 数字先弹大再回落，边上浮边淡出
            var rt = _damageFloater.rectTransform;
            var parent = rt.parent as RectTransform;
            LiftFloater();
            var home = FloaterHome(parent);
            var color = _damageFloater.color;
            var duration = BattlePresentationSpeed.ScaleDuration(FloaterDuration);
            var elapsed = 0f;
            while (elapsed < duration && _damageFloater != null)
            {
                elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(elapsed / duration);
                var pop = t < 0.18f ? Mathf.Lerp(0.6f, _floaterPunch, t / 0.18f) : Mathf.Lerp(_floaterPunch, 1f, (t - 0.18f) / 0.25f);
                rt.localScale = new Vector3(pop, pop, 1f);
                rt.anchoredPosition = home + new Vector2(0f, FloaterRise * Mathf.Sqrt(t));
                color.a = t < 0.65f ? 1f : 1f - (t - 0.65f) / 0.35f;
                _damageFloater.color = color;
                yield return null;
            }

            if (_damageFloater != null)
            {
                rt.localScale = Vector3.one;
                rt.anchoredPosition = home;
                _damageFloater.gameObject.SetActive(false);
            }

            _damageHideRoutine = null;
        }
    }
}
