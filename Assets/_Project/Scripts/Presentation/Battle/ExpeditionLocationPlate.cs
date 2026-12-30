using Grimhand.Content;
using Grimhand.Expedition;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    /// <summary>屏幕上方的地名牌：区域名 + 层数。选路界面与随时查看的地图共用。</summary>
    public sealed class ExpeditionLocationPlate
    {
        static readonly Color TitleColor = new(0.95f, 0.88f, 0.72f, 1f);
        static readonly Color FloorColor = new(0.82f, 0.78f, 0.72f, 1f);

        readonly Text _title;
        readonly Text _floor;

        public RectTransform Rect { get; }

        public ExpeditionLocationPlate(Transform parent, BattleUiIconCatalogSO icons)
        {
            var go = new GameObject("LocationPlate", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Rect = go.GetComponent<RectTransform>();
            Rect.anchorMin = Rect.anchorMax = Rect.pivot = new Vector2(0.5f, 1f);
            Rect.anchoredPosition = new Vector2(0f, -18f);
            Rect.sizeDelta = new Vector2(620f, 320f);

            var image = go.GetComponent<Image>();
            image.sprite = icons != null ? icons.UiChoosingPathLocationPlate : null;
            image.preserveAspect = true;
            image.color = image.sprite != null ? Color.white : new Color(0.12f, 0.1f, 0.14f, 0.92f);
            image.raycastTarget = false;

            _title = CreateText("RegionTitle", 40, FontStyle.Bold, TitleColor, new Vector2(0.18f, 0.62f), new Vector2(0.82f, 0.90f));
            _floor = CreateText("FloorText", 22, FontStyle.Normal, FloorColor, new Vector2(0.22f, 0.40f), new Vector2(0.78f, 0.58f));
        }

        public void Bind(ExpeditionRunState run)
        {
            var layer = ExpeditionPathArt.ResolvePresentationLayer(run);
            var total = run?.Map?.ChapterLayerCount ?? run?.TargetBattleCount ?? layer;
            _title.text = ExpeditionPathArt.ResolveRegionDisplayName(layer);
            _floor.text = run is { Difficulty: > 0 }
                ? $"第 {layer} / {total} 层 · 契约 {run.Difficulty}"
                : $"第 {layer} / {total} 层";
        }

        Text CreateText(string name, int size, FontStyle style, Color color, Vector2 min, Vector2 max)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(Rect, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var text = go.GetComponent<Text>();
            text.font = UiFonts.Body;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }
    }
}
