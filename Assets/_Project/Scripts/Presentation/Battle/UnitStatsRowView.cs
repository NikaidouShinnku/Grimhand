using Grimhand.Battle.Model;
using Grimhand.Content;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    public sealed class UnitStatsRowView : MonoBehaviour
    {
        const int IconSize = 28;
        const int FontSize = 18;
        const int HpChipWidth = 150;
        const int ArmChipWidth = 64;
        const int StatChipWidth = 72;
        const int ChipHeight = 32;
        const float BarLeft = 24f;
        const float BarHeight = 20f;

        static readonly Color PlayerFill = new(0.27f, 0.62f, 0.33f, 1f);
        static readonly Color EnemyFill = new(0.70f, 0.16f, 0.17f, 1f);
        static readonly Color LowHpFill = new(0.92f, 0.42f, 0.16f, 1f);
        static readonly Color TrailFill = new(0.98f, 0.86f, 0.62f, 1f);
        static readonly Color ArmorEdge = new(0.45f, 0.72f, 0.95f, 1f);
        static readonly Color PlainEdge = new(0.05f, 0.04f, 0.05f, 0.95f);
        const float LowHpThreshold = 0.3f;

        struct StatChip
        {
            public GameObject Root;
            public Image Icon;
            public Text Value;
        }

        StatChip _hp;
        StatChip _arm;
        StatChip _bonus;
        StatChip _spd;
        bool _built;

        Image _barEdge;
        RectTransform _barFill;
        RectTransform _barTrail;
        Image _barFillImage;
        float _fillTarget = 1f;
        float _fillShown = 1f;
        float _trailShown = 1f;
        float _trailDelay;
        string _barUnitId = "";
        bool _barIsPlayer;

        public void Refresh(
            CombatantState unit,
            BattleUiIconCatalogSO icons,
            bool hpOnly = true,
            int? hpOverride = null,
            int? maxHpOverride = null,
            int? blockOverride = null,
            int pendingIronWallAttackBonus = 0)
        {
            EnsureBuilt();

            if (unit == null)
            {
                SetChipVisible(_hp, false);
                SetChipVisible(_arm, false);
                SetChipVisible(_bonus, false);
                SetChipVisible(_spd, false);
                gameObject.SetActive(false);
                return;
            }

            if (!gameObject.activeSelf)
                gameObject.SetActive(true);

            var hp = hpOverride ?? unit.Hp;
            var maxHp = maxHpOverride ?? unit.MaxHp;
            SetChip(_hp, icons?.HpIcon, $"{hp}/{maxHp}");
            RefreshBar(unit, hp, maxHp, blockOverride ?? unit.Block);

            var block = blockOverride ?? unit.Block;
            var ironWallPending = pendingIronWallAttackBonus > 0
                ? pendingIronWallAttackBonus
                : unit.TalentIronWallPendingDamageBonus;
            var showIronWallPending = ironWallPending > 0;
            var showArmor = !showIronWallPending && block >= 1;
            SetChipVisible(_arm, showArmor);
            if (showArmor)
                SetChip(_arm, icons?.ArmorIcon, block.ToString());

            SetChipVisible(_bonus, showIronWallPending);
            if (showIronWallPending)
                SetChip(_bonus, icons?.AttackIcon, $"+{ironWallPending}");

            SetChipVisible(_spd, !hpOnly);
            if (!hpOnly)
                SetChip(_spd, icons?.SpeedIcon, Grimhand.Battle.Rules.StatusRules.GetEffectiveSpeed(unit).ToString());
        }

        void EnsureBuilt()
        {
            if (_built)
                return;

            ClearStaleLayout();

            _built = true;

            var layout = gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 6;
            layout.padding = new RectOffset(4, 4, 2, 2);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            _hp = CreateChip("HP", HpChipWidth);
            BuildHpBar();
            _arm = CreateChip("ARM", ArmChipWidth);
            _bonus = CreateChip("DMG", StatChipWidth);
            _spd = CreateChip("SPD", StatChipWidth);
        }

        /// <summary>血条压在心形图标右侧，数字居中叠在条上；有护甲时描边变蓝。</summary>
        void BuildHpBar()
        {
            _barEdge = CreateBarPart("HpBar", _hp.Root.transform, PlainEdge);
            _barEdge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var edgeRt = _barEdge.rectTransform;
            edgeRt.anchorMin = new Vector2(0f, 0.5f);
            edgeRt.anchorMax = new Vector2(1f, 0.5f);
            edgeRt.offsetMin = new Vector2(BarLeft, -BarHeight * 0.5f);
            edgeRt.offsetMax = new Vector2(0f, BarHeight * 0.5f);
            _barEdge.transform.SetAsFirstSibling();

            var back = CreateBarPart("Back", _barEdge.transform, new Color(0.16f, 0.09f, 0.10f, 1f));
            Inset(back.rectTransform, 2f);

            _barTrail = CreateBarPart("Trail", back.transform, TrailFill).rectTransform;
            _barFillImage = CreateBarPart("Fill", back.transform, EnemyFill);
            _barFill = _barFillImage.rectTransform;
            Inset(_barTrail, 0f);
            Inset(_barFill, 0f);

            var gloss = CreateBarPart("Gloss", _barFill, new Color(1f, 1f, 1f, 0.16f)).rectTransform;
            gloss.anchorMin = new Vector2(0f, 0.55f);
            gloss.anchorMax = Vector2.one;
            gloss.offsetMin = gloss.offsetMax = Vector2.zero;

            var label = _hp.Value;
            label.gameObject.GetComponent<LayoutElement>().ignoreLayout = true;
            label.transform.SetAsLastSibling();
            label.alignment = TextAnchor.MiddleCenter;
            label.fontSize = 17;
            var labelRt = label.rectTransform;
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = new Vector2(BarLeft, 0f);
            labelRt.offsetMax = Vector2.zero;
        }

        static Image CreateBarPart(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static void Inset(RectTransform rt, float inset)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        void RefreshBar(CombatantState unit, int hp, int maxHp, int block)
        {
            var target = maxHp > 0 ? Mathf.Clamp01(hp / (float)maxHp) : 0f;
            _barIsPlayer = unit.Team == TeamSide.Player;
            if (_barUnitId != unit.Id)
            {
                _barUnitId = unit.Id;
                _fillShown = _trailShown = target;
            }
            else if (target < _fillTarget - 0.0001f)
            {
                _trailDelay = 0.3f;
            }

            _fillTarget = target;
            if (target > _trailShown)
                _trailShown = target;
            _barEdge.color = block > 0 ? ArmorEdge : PlainEdge;
            ApplyBar();
        }

        void Update()
        {
            if (!_built || _barFill == null)
                return;

            var delta = Time.unscaledDeltaTime;
            _fillShown = Mathf.MoveTowards(_fillShown, _fillTarget, Mathf.Max(0.6f, Mathf.Abs(_fillShown - _fillTarget) * 9f) * delta);
            if (_trailDelay > 0f)
                _trailDelay -= delta;
            else
                _trailShown = Mathf.MoveTowards(_trailShown, _fillTarget, 0.7f * delta);
            ApplyBar();
        }

        void ApplyBar()
        {
            _barFill.anchorMax = new Vector2(_fillShown, 1f);
            _barTrail.anchorMax = new Vector2(Mathf.Max(_trailShown, _fillShown), 1f);
            var color = _barIsPlayer ? PlayerFill : EnemyFill;
            if (_barIsPlayer && _fillTarget <= LowHpThreshold)
                color = Color.Lerp(LowHpFill, Color.white, 0.18f + 0.18f * Mathf.Sin(Time.unscaledTime * 6f));
            _barFillImage.color = color;
        }

        void ClearStaleLayout()
        {
            for (var i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);

            foreach (var fitter in GetComponents<ContentSizeFitter>())
                Destroy(fitter);

            foreach (var group in GetComponents<LayoutGroup>())
                Destroy(group);
        }

        StatChip CreateChip(string label, int width)
        {
            var root = new GameObject(label, typeof(RectTransform));
            root.transform.SetParent(transform, false);

            var rootRt = root.GetComponent<RectTransform>();
            rootRt.sizeDelta = new Vector2(width, ChipHeight);

            var hlg = root.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4;
            hlg.padding = new RectOffset(2, 4, 0, 0);
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(root.transform, false);
            var iconRt = iconGo.GetComponent<RectTransform>();
            iconRt.sizeDelta = new Vector2(IconSize, IconSize);
            var iconLe = iconGo.AddComponent<LayoutElement>();
            iconLe.preferredWidth = IconSize;
            iconLe.preferredHeight = IconSize;
            var icon = iconGo.GetComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            var textGo = new GameObject("Value", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(root.transform, false);
            var text = textGo.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = FontSize;
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var outline = textGo.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(1.2f, -1.2f);
            var textLe = textGo.AddComponent<LayoutElement>();
            textLe.flexibleWidth = 1;
            textLe.minWidth = 20;

            return new StatChip { Root = root, Icon = icon, Value = text };
        }

        static void SetChip(StatChip chip, Sprite icon, string value)
        {
            if (chip.Value != null)
                chip.Value.text = value;

            if (chip.Icon == null)
                return;

            chip.Icon.sprite = icon;
            chip.Icon.enabled = icon != null;
            chip.Icon.color = Color.white;
        }

        static void SetChipVisible(StatChip chip, bool visible)
        {
            if (chip.Root != null)
                chip.Root.SetActive(visible);
        }

        public RectTransform HpChipRect
        {
            get
            {
                EnsureBuilt();
                return _hp.Root != null ? _hp.Root.transform as RectTransform : null;
            }
        }

        public RectTransform ArmorChipRect
        {
            get
            {
                EnsureBuilt();
                return _arm.Root != null && _arm.Root.activeSelf
                    ? _arm.Root.transform as RectTransform
                    : null;
            }
        }
    }
}
