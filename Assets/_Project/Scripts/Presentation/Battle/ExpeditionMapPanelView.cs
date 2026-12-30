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
        static readonly Vector2 GraphSize = new(1660f, 640f);

        BattleSession _session;
        Transform _parent;
        RectTransform _overlayRoot;
        ExpeditionMapGraphView _graph;
        Text _titleText;
        bool _open;

        public bool IsOpen => _open;

        public void Initialize(BattleSession session, Transform parent, BattleUiIconCatalogSO icons)
        {
            _session = session;
            _parent = parent;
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
            var map = _session.Expedition.Run.Map;
            _titleText.text = BuildTitle(map);
            _graph.Show(_session.Expedition, null);
        }

        static string BuildTitle(ExpeditionMapState map)
        {
            if (map == null)
                return "远征地图";

            if (map.ChapterLayerCount != ExpeditionRegionRules.FullLayerCount)
                return $"远征地图 · {map.NodesCompleted} / {map.ChapterLayerCount} 层";

            var layer = Mathf.Clamp(map.NodesCompleted + 1, 1, map.ChapterLayerCount);
            var chapter = ExpeditionRegionRules.ChapterOf(layer);
            return $"第 {chapter} 章 · {ExpeditionRegionRules.ChapterName(chapter)}";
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
            blockerGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.72f);
            var blockerButton = blockerGo.GetComponent<Button>();
            blockerButton.transition = Selectable.Transition.None;
            blockerButton.onClick.AddListener(Toggle);

            _graph = ExpeditionMapGraphView.Create(_overlayRoot, GraphSize);

            _titleText = CreateLabel("Title", 34, new Color(0.95f, 0.85f, 0.55f, 1f));
            var titleRt = _titleText.rectTransform;
            titleRt.anchorMin = titleRt.anchorMax = new Vector2(0.5f, 0.5f);
            titleRt.sizeDelta = new Vector2(900f, 56f);
            titleRt.anchoredPosition = new Vector2(0f, GraphSize.y * 0.5f + 40f);

            var hint = CreateLabel("Hint", 18, new Color(0.75f, 0.71f, 0.66f, 1f));
            hint.text = "点击空白处关闭";
            var hintRt = hint.rectTransform;
            hintRt.anchorMin = hintRt.anchorMax = new Vector2(0.5f, 0.5f);
            hintRt.sizeDelta = new Vector2(600f, 34f);
            hintRt.anchoredPosition = new Vector2(0f, -GraphSize.y * 0.5f - 30f);

            _overlayRoot.gameObject.SetActive(false);
        }

        Text CreateLabel(string name, int size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline));
            go.transform.SetParent(_overlayRoot, false);
            var text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.raycastTarget = false;
            go.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
            return text;
        }
    }
}
