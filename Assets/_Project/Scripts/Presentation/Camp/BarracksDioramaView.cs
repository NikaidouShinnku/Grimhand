using System.Collections.Generic;
using Grimhand.Content;
using Grimhand.Expedition;
using Grimhand.Expedition.Model;
using Grimhand.Presentation.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Camp
{
    /// <summary>军营入口：桌上的三个小人和牌板上的头像跟随当前编队。</summary>
    [DisallowMultipleComponent]
    public sealed class BarracksDioramaView : MonoBehaviour
    {
        const float ArtWidth = 1672f;
        const float ArtHeight = 941f;
        const float FigureHeight = 134f;
        const float BustSize = 74f;

        // 像素坐标，原点在底图左上角
        static readonly Vector2[] FigureFeet = { new(414f, 543f), new(537f, 539f), new(650f, 543f) };
        static readonly Vector2[] BustCenters =
        {
            new(972.7f, 396.7f), new(1094f, 396.7f), new(1214.3f, 396.7f), new(971.7f, 540.7f), new(1096f, 540.7f)
        };

        readonly List<GameObject> _spawned = new();

        public static BarracksDioramaView Create(Transform parent)
        {
            var go = CampUiRuntime.CreateRect("Diorama", parent);
            CampUiRuntime.StretchFull(go.GetComponent<RectTransform>());
            var view = go.AddComponent<BarracksDioramaView>();
            Patch(go.transform, "barracks_table", 330f, 360f, 430f, 250f);
            Patch(go.transform, "barracks_board", 890f, 330f, 400f, 260f);
            return view;
        }

        public void Refresh(CampRosterState roster, CampMetaState meta, CharacterVisualCatalogSO visuals)
        {
            foreach (var go in _spawned)
                Destroy(go);
            _spawned.Clear();
            if (roster == null || visuals == null)
                return;

            var shown = new List<string>();
            for (var i = 0; i < CampFormationDisplay.VisualOrderMemberIndices.Length; i++)
            {
                var member = CampFormationDisplay.VisualOrderMemberIndices[i];
                var id = member < roster.Members.Count ? roster.Members[member]?.CharacterDefinitionId : null;
                if (string.IsNullOrEmpty(id))
                    continue;

                shown.Add(id);
                AddFigure(id, FigureFeet[i], visuals);
            }

            if (shown.Count == 0)
                return;

            // 前三张是出战的人，后面依次放其他已解锁的角色
            foreach (var id in CampRosterBuilder.PlayableCharacterIds)
            {
                if (!shown.Contains(id) && CharacterUnlockRules.IsUnlocked(meta, id))
                    shown.Add(id);
            }

            for (var i = 0; i < BustCenters.Length; i++)
                AddBust(shown[i % shown.Count], BustCenters[i], visuals);
        }

        void AddFigure(string id, Vector2 feet, CharacterVisualCatalogSO visuals)
        {
            var image = CampUiRuntime.CreateImage("Figure_" + id, transform, Color.white);
            image.raycastTarget = false;
            var sprite = visuals.GetPortrait(id);
            image.sprite = sprite;
            if (sprite != null)
            {
                // 各角色画布留白不同：按可见身高统一大小，脚踩在底座上
                var body = IdleAnimationFrameNormalizer.GetVisibleBounds(sprite);
                var scale = FigureHeight / Mathf.Max(1f, body.height);
                var width = sprite.rect.width * scale;
                var height = sprite.rect.height * scale;
                Place(image.rectTransform,
                    feet.x - body.center.x * scale, feet.y - height + body.yMin * scale, width, height);
            }

            image.color = new Color(0.90f, 0.86f, 0.82f, 1f);
            _spawned.Add(image.gameObject);
        }

        void AddBust(string id, Vector2 center, CharacterVisualCatalogSO visuals)
        {
            var frame = CampUiRuntime.CreateImage("Bust_" + id, transform, Color.white);
            frame.sprite = UiSkin.Get("barracks_bust");
            frame.raycastTarget = false;
            Place(frame.rectTransform, center.x - BustSize * 0.5f, center.y - BustSize * 0.5f, BustSize, BustSize);
            frame.gameObject.AddComponent<Mask>().showMaskGraphic = false;

            var bust = CampUiRuntime.CreateImage("Art", frame.transform, new Color(0.92f, 0.90f, 0.88f, 1f));
            bust.sprite = visuals.GetCardPortrait(id);
            bust.preserveAspect = true;
            bust.raycastTarget = false;
            CampUiRuntime.StretchFull(bust.rectTransform);
            _spawned.Add(frame.gameObject);
        }

        static void Patch(Transform parent, string sprite, float x, float y, float width, float height)
        {
            var image = UiSkin.Create(sprite, parent, sprite);
            Place(image.rectTransform, x, y, width, height);
        }

        static void Place(RectTransform rt, float x, float y, float width, float height) =>
            CampUiRuntime.SetAnchored(
                rt, x / ArtWidth, 1f - (y + height) / ArtHeight, (x + width) / ArtWidth, 1f - y / ArtHeight);
    }
}
