using System;
using Grimhand.Presentation.Audio;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Camp
{
    /// <summary>主菜单、暂停菜单共用的金属横牌按钮，文字随语言切换。</summary>
    [DisallowMultipleComponent]
    public sealed class MenuPlateButton : MonoBehaviour
    {
        const float Width = 392f;
        const float Height = 104f;
        const float Spacing = 12f;
        const float HoverScale = 1.05f;

        static readonly Color LabelColor = new(0.99f, 0.95f, 0.82f, 1f);
        static readonly Color LabelDisabled = new(0.62f, 0.60f, 0.62f, 0.75f);
        static readonly Color PlateDisabled = new(0.42f, 0.42f, 0.46f, 0.80f);

        Image _plate;
        Text _label;
        Button _button;

        public bool Interactable
        {
            get => _button.interactable;
            set
            {
                _button.interactable = value;
                _plate.color = value ? Color.white : PlateDisabled;
                _label.color = value ? LabelColor : LabelDisabled;
            }
        }

        /// <summary>竖排容器，按钮依次加进来即可。</summary>
        public static RectTransform CreateColumn(Transform parent, Vector2 anchor, int count)
        {
            var column = CampUiRuntime.CreateRect("MenuButtons", parent).GetComponent<RectTransform>();
            column.anchorMin = column.anchorMax = anchor;
            column.pivot = new Vector2(0.5f, 0.5f);
            column.sizeDelta = new Vector2(Width, count * Height + (count - 1) * Spacing);
            return column;
        }

        public static MenuPlateButton Create(RectTransform column, string plate, string label, Action onClick)
        {
            var index = column.childCount;
            var go = CampUiRuntime.CreateRect(label, column);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(Width, Height);
            rt.anchoredPosition = new Vector2(0f, -index * (Height + Spacing) - Height * 0.5f);

            var view = go.AddComponent<MenuPlateButton>();
            view._plate = go.AddComponent<Image>();
            view._plate.sprite = UiSkin.Get(plate);
            view._label = CampUiRuntime.CreateText(rt, label, 34, FontStyle.Bold, TextAnchor.MiddleCenter);
            CampUiRuntime.Stretch(view._label.rectTransform, 52f, 4f, -52f, -2f);
            view._label.raycastTarget = false;
            var shadow = view._label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.75f);
            shadow.effectDistance = new Vector2(2f, -3f);

            var group = go.AddComponent<CanvasGroup>();
            go.AddComponent<CampBuildingHoverView>().Bind(rt, group, HoverScale, hideWhenIdle: false);
            view._button = go.AddComponent<Button>();
            view._button.targetGraphic = view._plate;
            view._button.transition = Selectable.Transition.None;
            view._button.onClick.AddListener(() => onClick?.Invoke());
            UiAudioHooks.WireButton(view._button, menuStyle: true);
            view.Interactable = true;
            return view;
        }
    }
}
