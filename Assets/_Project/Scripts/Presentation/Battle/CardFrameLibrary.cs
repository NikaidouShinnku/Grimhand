using System.Collections.Generic;
using UnityEngine;

namespace Grimhand.Presentation.Battle
{
    /// <summary>圆窗镂空的卡框（Resources/CardFrames，与原卡框贴图同名）。</summary>
    public static class CardFrameLibrary
    {
        static readonly Dictionary<string, Sprite> Cache = new();

        public static Sprite WithOpenWindow(Sprite frame)
        {
            if (frame == null || frame.texture == null)
                return null;

            var name = frame.texture.name;
            if (Cache.TryGetValue(name, out var cached) && cached != null)
                return cached;

            var sprite = Resources.Load<Sprite>("CardFrames/" + name);
            Cache[name] = sprite;
            return sprite;
        }
    }
}
