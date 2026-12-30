using Grimhand.Content;
using Grimhand.Expedition;
using Grimhand.Expedition.Model;
using Grimhand.Presentation.Audio;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    /// <summary>随时可以打开查看的远征地图面板（只读）。</summary>
    [DisallowMultipleComponent]
    public sealed class ExpeditionMapPanelView : MonoBehaviour
    {
        BattleSession _session;
        Transform _parent;
        RectTransform _overlayRoot;
        ExpeditionMapGraphView _graph;
        ExpeditionLocationPlate _location;
        BattleUiIconCatalogSO _icons;
        bool _open;

        public bool IsOpen => _open;

        public void Initialize(BattleSession session, Transform parent, BattleUiIconCatalogSO icons)
        {
            _session = session;
            _parent = parent;
            _icons = icons;
            EnsureBuilt();
        }

        public void Toggle()
        {
            EnsureBuilt();
            if (_open)
                Close();
            else
                Open();
        }

        public void Hide()
        {
            if (_open)
                Close();
        }

        void Open()
        {
            if (_overlayRoot == null)
                return;

            _open = true;
            _overlayRoot.gameObject.SetActive(true);
            GameAudioService.Instance?.PlayUiMapOpen();
            BringToFront();
            Refresh();
        }

        void Close()
        {
            _open = false;
            if (_overlayRoot != null)
                _overlayRoot.gameObject.SetActive(false);
            GameAudioService.Instance?.PlayUiMapClose();
        }

        public void Refresh()
        {
            if (!_open || _graph == null || _session == null || !_session.IsExpeditionMode)
                return;

            BringToFront();
            _location.Bind(_session.Expedition.Run);
            _graph.Show(_session.Expedition, null);
        }

        void BringToFront()
        {
            if (_overlayRoot == null || _parent == null)
                return;

            ExpeditionMapOverlayLayer.MountToFront(_overlayRoot, _parent);
            ExpeditionMapOverlayLayer.BringLayerToFront(_parent);
        }

        void EnsureBuilt()
        {
            if (_overlayRoot != null || _parent == null)
                return;

            var overlayGo = new GameObject("ExpeditionMapOverlay", typeof(RectTransform));
            overlayGo.transform.SetParent(_parent, false);
            _overlayRoot = overlayGo.GetComponent<RectTransform>();
            ExpeditionMapOverlayLayer.MountToFront(_overlayRoot, _parent);

            var blockerGo = new GameObject("Blocker", typeof(RectTransform), typeof(Image), typeof(Button));
            blockerGo.transform.SetParent(_overlayRoot, false);
            var blockerRt = blockerGo.GetComponent<RectTransform>();
            blockerRt.anchorMin = Vector2.zero;
            blockerRt.anchorMax = Vector2.one;
            blockerRt.offsetMin = Vector2.zero;
            blockerRt.offsetMax = Vector2.zero;
            blockerGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.86f);
            var blockerButton = blockerGo.GetComponent<Button>();
            blockerButton.transition = Selectable.Transition.None;
            blockerButton.onClick.AddListener(Toggle);

            _location = new ExpeditionLocationPlate(_overlayRoot, _icons);
            _graph = ExpeditionMapGraphView.Create(_overlayRoot);
            BuildCloseButton();

            _overlayRoot.gameObject.SetActive(false);
        }

        void BuildCloseButton()
        {
            var image = UiSkin.Create("Close", _overlayRoot, "square", raycast: true);
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(64f, 59f);
            rt.anchoredPosition = new Vector2(
                ExpeditionMapGraphView.Size.x * 0.5f - 14f,
                ExpeditionMapGraphView.BottomOffset + ExpeditionMapGraphView.Size.y - 40f);
            var go = new GameObject("X", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(rt, false);
            var text = go.GetComponent<Text>();
            text.font = UiFonts.Body;
            text.fontSize = 30;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = UiSkin.Gold;
            text.text = "×";
            text.raycastTarget = false;
            var textRt = text.rectTransform;
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = textRt.offsetMax = Vector2.zero;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(Toggle);
            BattleButtonPressFeedback.Apply(button);
            UiAudioHooks.WireButton(button);
        }
    }
}
