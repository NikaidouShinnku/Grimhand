using System;
using Grimhand.Content;
using Grimhand.Presentation.Audio;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Camp
{
    /// <summary>设置：音乐 / 音效 / 分辨率；底板 event_plate，返回 button6。</summary>
    [DisallowMultipleComponent]
    public sealed class GameSettingsOverlayView : MonoBehaviour
    {
        // event_plate 约 1203×1308，略竖长
        const float PanelWidth = 660f;
        const float PanelHeight = 700f;
        const float ButtonAspect = 512f / 216f;
        const float ButtonHoverScale = 1.06f;
        const int LayoutVersion = 8;

        static readonly Color TitleColor = new(0.95f, 0.85f, 0.55f, 1f);
        static readonly Color LabelColor = new(0.92f, 0.90f, 0.84f, 1f);
        static readonly Color ButtonLabelColor = new(0.96f, 0.92f, 0.78f, 1f);

        // 板内槽位（原点左下）；边距避开装饰框
        static readonly Vector4 ZoneTitle = new(0.12f, 0.855f, 0.88f, 0.945f);
        static readonly Vector4 ZoneBack = new(0.34f, 0.055f, 0.66f, 0.15f);

        [SerializeField] BattleUiIconCatalogSO uiIcons;

        bool _built;
        int _builtVersion = -1;
        RectTransform _root;
        Slider _musicSlider;
        Slider _sfxSlider;
        Text _musicValue;
        Text _sfxValue;
        Text _resolutionLabel;
        Toggle _fullscreenToggle;
        Action _onClose;
        int _resolutionIndex;

        public bool IsOpen => _root != null && _root.gameObject.activeSelf;

        public void ConfigureArt(BattleUiIconCatalogSO icons) => uiIcons = icons;

        public void Initialize(Action onClose, BattleUiIconCatalogSO icons = null)
        {
            if (icons != null)
                uiIcons = icons;
            _onClose = onClose;
            EnsureBuilt();
        }

        public void Show()
        {
            // GameMenu 在 Canvas 上常盖在 CampOverlays 之上；需要把自身（及祖先）提到最前。
            gameObject.SetActive(true);
            EnsureBuilt();
            _musicSlider.SetValueWithoutNotify(GameSettings.MusicVolume);
            _sfxSlider.SetValueWithoutNotify(GameSettings.SfxVolume);
            RefreshVolumeLabels();
            _resolutionIndex = GameSettings.FindClosestPresetIndex();
            RefreshResolutionLabel();
            if (_fullscreenToggle != null)
                _fullscreenToggle.SetIsOnWithoutNotify(GameSettings.Fullscreen);
            _root.gameObject.SetActive(true);
            BringToFrontUnderCanvas();
        }

        public void Hide()
        {
            if (_root != null)
                _root.gameObject.SetActive(false);
        }

        void BringToFrontUnderCanvas()
        {
            var t = transform;
            while (t != null)
            {
                t.SetAsLastSibling();
                if (t.parent == null || t.parent.GetComponent<Canvas>() != null)
                    break;
                t = t.parent;
            }
        }

        void EnsureBuilt()
        {
            if (_built && _builtVersion == LayoutVersion)
                return;

            if (_root != null)
                Destroy(_root.gameObject);

            _built = true;
            _builtVersion = LayoutVersion;
            var hostRt = GetComponent<RectTransform>();
            if (hostRt == null)
                hostRt = gameObject.AddComponent<RectTransform>();
            CampUiRuntime.StretchFull(hostRt);

            _root = CampUiRuntime.CreateRect("SettingsRoot", transform).GetComponent<RectTransform>();
            CampUiRuntime.StretchFull(_root);

            // 高于 ESC 菜单（5000），否则局内 ESC→设置会被挡住
            var overlayCanvas = _root.gameObject.GetComponent<Canvas>();
            if (overlayCanvas == null)
                overlayCanvas = _root.gameObject.AddComponent<Canvas>();
            overlayCanvas.overrideSorting = true;
            overlayCanvas.sortingOrder = 5200;
            if (_root.GetComponent<GraphicRaycaster>() == null)
                _root.gameObject.AddComponent<GraphicRaycaster>();

            var backdrop = CampUiRuntime.CreateImage("Backdrop", _root, new Color(0f, 0f, 0f, 0.72f));
            CampUiRuntime.StretchFull(backdrop.rectTransform);

            var panelImg = CampUiRuntime.CreateImage("Panel", _root, Color.white);
            var panel = panelImg.rectTransform;
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);
            panelImg.preserveAspect = false;
            panelImg.raycastTarget = true;

            var plate = uiIcons != null ? uiIcons.UiEventPlate : null;
            if (plate != null)
            {
                panelImg.sprite = plate;
                panelImg.color = Color.white;
                panelImg.type = Image.Type.Simple;
            }
            else
            {
                panelImg.sprite = null;
                panelImg.color = new Color(0.08f, 0.09f, 0.12f, 0.98f);
                Debug.LogWarning("[Settings] 缺少 UiEventPlate，请执行 Grimhand → Content → Refresh UI Visual Catalogs。");
            }

            var title = CampUiRuntime.CreateText(panel, "设置", 34, FontStyle.Bold, TextAnchor.MiddleCenter);
            CampUiRuntime.SetAnchored(title.rectTransform, ZoneTitle.x, ZoneTitle.y, ZoneTitle.z, ZoneTitle.w);
            title.color = TitleColor;
            title.raycastTarget = false;

            var divider = UiSkin.Create("Divider", panel, "track");
            divider.rectTransform.sizeDelta = new Vector2(420f, 20f);
            divider.rectTransform.anchoredPosition = new Vector2(0f, PanelHeight * 0.335f);
            divider.color = new Color(1f, 1f, 1f, 0.9f);

            _musicSlider = CreateVolumeRow(panel, 0, "音乐", GameSettings.MusicVolume, out _musicValue, v =>
            {
                GameSettings.MusicVolume = v;
                GameSettings.ApplyAudioVolumes();
                GameSettings.Save();
                RefreshVolumeLabels();
            });
            _sfxSlider = CreateVolumeRow(panel, 1, "音效", GameSettings.SfxVolume, out _sfxValue, v =>
            {
                GameSettings.SfxVolume = v;
                GameSettings.ApplyAudioVolumes();
                GameSettings.Save();
                RefreshVolumeLabels();
            });

            _resolutionLabel = UiControls.CreateStepper(
                CreateRow(panel, 2, "分辨率"), ControlWidth, () => StepResolution(-1), () => StepResolution(1));
            AlignLeft(_resolutionLabel.transform.parent.parent);

            _fullscreenToggle = UiControls.CreateToggle(CreateRow(panel, 3, "全屏"), GameSettings.Fullscreen, v =>
            {
                GameSettings.Fullscreen = v;
                GameSettings.ApplyDisplaySettings();
                GameSettings.Save();
            });
            AlignLeft(_fullscreenToggle.transform);

            var languageRow = CreateRow(panel, 4, "语言");
            var refreshLanguage = UiControls.CreateTabs(
                languageRow, ControlWidth, new[] { "简体中文", "English" },
                index => Localization.GameLanguage.Set(index == 1));
            AlignLeft(languageRow.GetChild(languageRow.childCount - 1));
            void OnLanguageChanged() => refreshLanguage(Localization.GameLanguage.IsEnglish ? 1 : 0);
            Localization.GameLanguage.Changed += OnLanguageChanged;
            OnLanguageChanged();

            CreateBackButton(panel);

            _root.gameObject.SetActive(false);
        }

        void CreateBackButton(RectTransform panel)
        {
            var go = CampUiRuntime.CreateRect("Back", panel);
            var rt = go.GetComponent<RectTransform>();
            SetZoneCoverAspect(rt, ZoneBack, PanelWidth, PanelHeight, ButtonAspect);

            var img = go.AddComponent<Image>();
            img.color = Color.white;
            img.raycastTarget = true;
            img.preserveAspect = false;
            if (uiIcons != null && uiIcons.UiButton6 != null)
                img.sprite = uiIcons.UiButton6;
            else
                img.color = new Color(0.28f, 0.3f, 0.36f, 1f);

            var label = CampUiRuntime.CreateText(go.transform, "返回", 20, FontStyle.Bold, TextAnchor.MiddleCenter);
            CampUiRuntime.StretchFull(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(4f, 2f);
            label.rectTransform.offsetMax = new Vector2(-4f, -6f);
            label.color = ButtonLabelColor;
            label.raycastTarget = false;

            var group = go.AddComponent<CanvasGroup>();
            group.alpha = 1f;
            group.blocksRaycasts = true;
            group.interactable = true;
            var hover = go.AddComponent<CampBuildingHoverView>();
            hover.Bind(rt, group, ButtonHoverScale, hideWhenIdle: false);

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() =>
            {
                Hide();
                _onClose?.Invoke();
            });
            UiAudioHooks.WireButton(btn);
        }

        const float ControlWidth = 372f;
        const float RowHeight = 78f;
        const float FirstRowY = 176f;

        static RectTransform CreateRow(RectTransform panel, int index, string label)
        {
            var row = CampUiRuntime.CreateRect(label + "Row", panel).GetComponent<RectTransform>();
            row.anchorMin = row.anchorMax = row.pivot = new Vector2(0.5f, 0.5f);
            row.sizeDelta = new Vector2(520f, 60f);
            row.anchoredPosition = new Vector2(0f, FirstRowY - RowHeight * index);
            var text = CampUiRuntime.CreateText(row, label, 21, FontStyle.Bold, TextAnchor.MiddleLeft);
            CampUiRuntime.SetAnchored(text.rectTransform, 0f, 0f, 0.26f, 1f);
            text.color = LabelColor;
            text.raycastTarget = false;
            return row;
        }

        /// <summary>控件左边对齐在同一条竖线上。</summary>
        static void AlignLeft(Transform control)
        {
            var rt = (RectTransform)control;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(520f - ControlWidth, 0f);
        }

        static Slider CreateVolumeRow(
            RectTransform panel, int index, string label, float initial, out Text value, Action<float> onChanged)
        {
            const float valueWidth = 64f;
            var row = CreateRow(panel, index, label);
            var slider = UiControls.CreateSlider(row, ControlWidth - valueWidth, initial, onChanged);
            AlignLeft(slider.transform);
            value = CampUiRuntime.CreateText(row, "", 19, FontStyle.Bold, TextAnchor.MiddleRight);
            var rt = value.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
            rt.sizeDelta = new Vector2(valueWidth, 40f);
            rt.anchoredPosition = Vector2.zero;
            value.color = UiSkin.Cream;
            value.raycastTarget = false;
            return slider;
        }

        void RefreshVolumeLabels()
        {
            _musicValue.text = Mathf.RoundToInt(GameSettings.MusicVolume * 100f) + "%";
            _sfxValue.text = Mathf.RoundToInt(GameSettings.SfxVolume * 100f) + "%";
        }

        void StepResolution(int step)
        {
            var count = GameSettings.ResolutionPresets.Length;
            _resolutionIndex = (_resolutionIndex + step + count) % count;
            GameSettings.SetResolutionPreset(_resolutionIndex);
            RefreshResolutionLabel();
        }

        void RefreshResolutionLabel()
        {
            if (_resolutionLabel == null)
                return;

            var preset = GameSettings.ResolutionPresets[
                Mathf.Clamp(_resolutionIndex, 0, GameSettings.ResolutionPresets.Length - 1)];
            _resolutionLabel.text = $"{preset.x} × {preset.y}";
        }

        static void SetZoneCoverAspect(RectTransform rt, Vector4 zone, float plateW, float plateH, float aspect)
        {
            var cx = (zone.x + zone.z) * 0.5f;
            var cy = (zone.y + zone.w) * 0.5f;
            var rw = (zone.z - zone.x) * plateW;
            var rh = (zone.w - zone.y) * plateH;
            var bw = rw;
            var bh = bw / aspect;
            if (bh < rh)
            {
                bh = rh;
                bw = bh * aspect;
            }

            var nw = bw / plateW;
            var nh = bh / plateH;
            CampUiRuntime.SetAnchored(rt, cx - nw * 0.5f, cy - nh * 0.5f, cx + nw * 0.5f, cy + nh * 0.5f);
        }
    }
}
