using System;
using Grimhand.Presentation.Audio;
using Grimhand.Presentation.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Camp
{
    /// <summary>设置类控件：滑条、左右切换、开关、分段选择，统一用 UiSkin 的金属边框与紫晶。</summary>
    internal static class UiControls
    {
        internal static Slider CreateSlider(Transform parent, float width, float initial, Action<float> onChanged)
        {
            var root = CampUiRuntime.CreateRect("Slider", parent);
            var rootRt = root.GetComponent<RectTransform>();
            rootRt.sizeDelta = new Vector2(width, 40f);
            // 整条都能点
            var catcher = root.AddComponent<Image>();
            catcher.color = Color.clear;

            var track = UiSkin.Create("Track", root.transform, "track");
            Place(track.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 24f));

            var fillArea = CampUiRuntime.CreateRect("FillArea", root.transform).GetComponent<RectTransform>();
            Place(fillArea, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-44f, 9f));
            var fill = UiSkin.Create("Fill", fillArea, "fill");
            CampUiRuntime.StretchFull(fill.rectTransform);

            var handleArea = CampUiRuntime.CreateRect("HandleArea", root.transform).GetComponent<RectTransform>();
            Place(handleArea, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-44f, 0f));
            var handle = UiSkin.Create("Handle", handleArea, "gem", raycast: true);
            handle.preserveAspect = true;
            handle.rectTransform.sizeDelta = new Vector2(34f, 44f);

            var slider = root.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.SetValueWithoutNotify(Mathf.Clamp01(initial));
            slider.onValueChanged.AddListener(value => onChanged?.Invoke(value));
            // Slider 会改写锚点，这里只保留高度
            handle.rectTransform.sizeDelta = new Vector2(34f, 44f);
            return slider;
        }

        /// <summary>◀ 数值 ▶；返回中间的文本。</summary>
        internal static Text CreateStepper(Transform parent, float width, Action onPrevious, Action onNext)
        {
            var root = CampUiRuntime.CreateRect("Stepper", parent).GetComponent<RectTransform>();
            root.sizeDelta = new Vector2(width, 50f);
            CreateArrow(root, "arrow_left", 0f, onPrevious);
            CreateArrow(root, "arrow_right", 1f, onNext);

            var plate = UiSkin.Create("Value", root, "tab");
            plate.rectTransform.anchorMin = Vector2.zero;
            plate.rectTransform.anchorMax = Vector2.one;
            plate.rectTransform.offsetMin = new Vector2(60f, 0f);
            plate.rectTransform.offsetMax = new Vector2(-60f, 0f);
            var label = CampUiRuntime.CreateText(plate.transform, "", 19, FontStyle.Bold);
            CampUiRuntime.StretchFull(label.rectTransform);
            label.color = UiSkin.Cream;
            label.raycastTarget = false;
            return label;
        }

        static void CreateArrow(RectTransform parent, string arrow, float side, Action onClick)
        {
            var plate = UiSkin.Create(arrow, parent, "square", raycast: true);
            var rt = plate.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(side, 0.5f);
            rt.sizeDelta = new Vector2(54f, 50f);
            rt.anchoredPosition = Vector2.zero;
            var icon = UiSkin.Create("Icon", rt, arrow);
            icon.rectTransform.sizeDelta = new Vector2(30f, 30f);
            AddButton(plate, onClick);
        }

        internal static Toggle CreateToggle(Transform parent, bool initial, Action<bool> onChanged)
        {
            var plate = UiSkin.Create("Toggle", parent, "square", raycast: true);
            plate.rectTransform.sizeDelta = new Vector2(54f, 50f);
            var gem = UiSkin.Create("Gem", plate.transform, "gem");
            gem.preserveAspect = true;
            gem.rectTransform.sizeDelta = new Vector2(30f, 36f);
            var toggle = plate.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = plate;
            toggle.graphic = gem;
            toggle.SetIsOnWithoutNotify(initial);
            toggle.onValueChanged.AddListener(value =>
            {
                GameAudioService.Instance?.PlayUiButtonPress();
                onChanged?.Invoke(value);
            });
            return toggle;
        }

        /// <summary>两项以上的分段选择；返回刷新函数，参数是选中的下标。</summary>
        internal static Action<int> CreateTabs(Transform parent, float width, string[] labels, Action<int> onSelect)
        {
            const float gap = 10f;
            var root = CampUiRuntime.CreateRect("Tabs", parent).GetComponent<RectTransform>();
            root.sizeDelta = new Vector2(width, 50f);
            var tabWidth = (width - gap * (labels.Length - 1)) / labels.Length;
            var plates = new Image[labels.Length];
            var texts = new Text[labels.Length];
            for (var i = 0; i < labels.Length; i++)
            {
                var index = i;
                var plate = UiSkin.Create("Tab_" + labels[i], root, "tab", raycast: true);
                var rt = plate.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0.5f);
                rt.sizeDelta = new Vector2(tabWidth, 50f);
                rt.anchoredPosition = new Vector2((tabWidth + gap) * i, 0f);
                var text = CampUiRuntime.CreateText(plate.transform, labels[i], 20, FontStyle.Bold);
                CampUiRuntime.StretchFull(text.rectTransform);
                text.raycastTarget = false;
                text.gameObject.AddComponent<Localization.KeepOriginalText>();
                AddButton(plate, () => onSelect?.Invoke(index));
                plates[i] = plate;
                texts[i] = text;
            }

            return selected =>
            {
                for (var i = 0; i < plates.Length; i++)
                {
                    if (plates[i] == null)
                        return;

                    plates[i].sprite = UiSkin.Get(i == selected ? "tab_on" : "tab");
                    texts[i].color = i == selected ? new Color(1f, 0.93f, 0.70f, 1f) : UiSkin.Muted;
                }
            };
        }

        static void AddButton(Image image, Action onClick)
        {
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            BattleButtonPressFeedback.Apply(button);
            button.onClick.AddListener(() => onClick?.Invoke());
            UiAudioHooks.WireButton(button);
        }

        static void Place(RectTransform rt, Vector2 min, Vector2 max, Vector2 size)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = size;
        }
    }
}
