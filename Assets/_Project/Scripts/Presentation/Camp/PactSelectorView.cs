using System;
using System.Text;
using Grimhand.Expedition;
using Grimhand.Expedition.Model;
using Grimhand.Presentation.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Grimhand.Presentation.Camp
{
    /// <summary>出征界面的深渊契约选择：左右箭头换等级，悬停看全部生效规则。</summary>
    [DisallowMultipleComponent]
    public sealed class PactSelectorView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        const float RuleLineHeight = 30f;
        const float RulesWidth = 720f;

        static readonly Color NewRuleColor = new(1f, 0.80f, 0.46f, 1f);

        CampMetaState _meta;
        Action _onChanged;
        Text _title;
        Text _rule;
        Button _previous;
        Button _next;
        RectTransform _rules;
        Text _rulesText;

        public static PactSelectorView Create(Transform parent, Action onChanged)
        {
            var plate = UiSkin.Create("PactSelector", parent, "keyword", raycast: true);
            UiSkin.ApplyInfoPlate(plate);
            var view = plate.gameObject.AddComponent<PactSelectorView>();
            view._onChanged = onChanged;
            view.Build();
            return view;
        }

        void Build()
        {
            _title = CampUiRuntime.CreateText(transform, "", 24, FontStyle.Bold);
            CampUiRuntime.SetAnchored(_title.rectTransform, 0.12f, 0.50f, 0.88f, 0.92f);
            _title.color = UiSkin.Gold;
            _title.raycastTarget = false;
            _rule = CampUiRuntime.CreateText(transform, "", 18, FontStyle.Normal);
            CampUiRuntime.SetAnchored(_rule.rectTransform, 0.12f, 0.10f, 0.88f, 0.50f);
            _rule.color = UiSkin.Cream;
            _rule.raycastTarget = false;

            _previous = CreateArrow("arrow_left", 0f, -1);
            _next = CreateArrow("arrow_right", 1f, 1);

            var rules = UiSkin.Create("Rules", transform, "keyword");
            UiSkin.ApplyInfoPlate(rules);
            _rules = rules.rectTransform;
            _rules.anchorMin = _rules.anchorMax = new Vector2(0.5f, 1f);
            _rules.pivot = new Vector2(0.5f, 0f);
            _rules.anchoredPosition = new Vector2(0f, 10f);
            var canvas = rules.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 400;
            _rulesText = CampUiRuntime.CreateText(_rules, "", 20, FontStyle.Normal, TextAnchor.MiddleLeft);
            CampUiRuntime.Stretch(_rulesText.rectTransform, 26f, 16f, -26f, -16f);
            _rulesText.color = UiSkin.Cream;
            _rulesText.lineSpacing = 1.15f;
            _rulesText.raycastTarget = false;
            _rules.gameObject.SetActive(false);
        }

        Button CreateArrow(string sprite, float anchorX, int step)
        {
            var image = UiSkin.Create(sprite, transform, sprite, raycast: true);
            image.preserveAspect = true;
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(anchorX, 0.5f);
            rt.pivot = new Vector2(anchorX, 0.5f);
            rt.sizeDelta = new Vector2(46f, 46f);
            rt.anchoredPosition = new Vector2(anchorX < 0.5f ? 14f : -14f, 0f);
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.disabledColor = new Color(0.4f, 0.4f, 0.4f, 0.5f);
            button.colors = colors;
            button.onClick.AddListener(() => Step(step));
            UiAudioHooks.WireButton(button);
            return button;
        }

        /// <summary>还没打通过全程时整块不显示。</summary>
        public void Bind(CampMetaState meta)
        {
            _meta = meta;
            _rules.gameObject.SetActive(false);
            gameObject.SetActive(meta is { DifficultyUnlocked: > 0 });
            if (gameObject.activeSelf)
                Refresh();
        }

        void Step(int step)
        {
            var level = Mathf.Clamp(_meta.DifficultySelected + step, 0, DifficultyRules.Clamp(_meta.DifficultyUnlocked));
            if (level == _meta.DifficultySelected)
                return;

            _meta.DifficultySelected = level;
            _onChanged?.Invoke();
            Refresh();
        }

        void Refresh()
        {
            var level = DifficultyRules.ResolveSelected(_meta);
            _previous.interactable = level > 0;
            _next.interactable = level < DifficultyRules.Clamp(_meta.DifficultyUnlocked);
            if (level == 0)
            {
                _title.text = "普通远征";
                _rule.text = "不附加任何契约";
                _rules.gameObject.SetActive(false);
                return;
            }

            _title.text = $"深渊契约 {level}";
            _rule.text = $"带回营地的金币 +{level * DifficultyRules.GoldBonusPercentPerLevel}%";
            var lines = new StringBuilder();
            for (var i = 0; i < level; i++)
            {
                var entry = DifficultyRules.All[i];
                if (i > 0)
                    lines.Append('\n');
                var line = $"{i + 1}. {entry.Title}：{entry.Description}";
                lines.Append(i == level - 1
                    ? $"<color=#{ColorUtility.ToHtmlStringRGB(NewRuleColor)}>{line}</color>"
                    : line);
            }

            _rulesText.text = lines.ToString();
            _rules.sizeDelta = new Vector2(RulesWidth, level * RuleLineHeight + 36f);
        }

        public void OnPointerEnter(PointerEventData eventData) =>
            _rules.gameObject.SetActive(DifficultyRules.ResolveSelected(_meta) > 0);

        public void OnPointerExit(PointerEventData eventData) => _rules.gameObject.SetActive(false);
    }
}
