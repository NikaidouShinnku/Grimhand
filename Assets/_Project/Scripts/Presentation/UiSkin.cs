using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation
{
    /// <summary>通用 UI 小件（Resources/UiSkin），由项目自带底图裁制，保证各界面风格一致。</summary>
    public static class UiSkin
    {
        static readonly Dictionary<string, Sprite> Cache = new();

        public static readonly Color Gold = new(0.96f, 0.84f, 0.54f, 1f);
        public static readonly Color Cream = new(0.93f, 0.90f, 0.82f, 1f);
        public static readonly Color Muted = new(0.66f, 0.62f, 0.57f, 1f);

        public static Sprite Get(string name)
        {
            if (Cache.TryGetValue(name, out var cached) && cached != null)
                return cached;

            var sprite = Resources.Load<Sprite>("UiSkin/" + name);
            Cache[name] = sprite;
            return sprite;
        }

        /// <summary>九宫格贴图；pixelSize 是贴图一个像素在界面上占的宽度。</summary>
        public static void Slice(Image image, string name, float pixelSize = 2f)
        {
            image.sprite = Get(name);
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1f / Mathf.Max(0.1f, pixelSize);
        }

        /// <summary>所有悬浮说明、提示框共用的底板。</summary>
        public static void ApplyInfoPlate(Image image)
        {
            Slice(image, "keyword", 1.5f);
            image.preserveAspect = false;
            image.color = Color.white;
        }

        public static Image Create(string name, Transform parent, string sprite, bool raycast = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = Get(sprite);
            image.raycastTarget = raycast;
            return image;
        }
    }
}
