using System.Collections.Generic;
using UnityEngine;

namespace Grimhand.Presentation.Battle
{
    /// <summary>每张牌自己的卡图：Resources/CardArt/&lt;cardId&gt;.png，缺图时由调用方回落到角色立绘。</summary>
    public static class CardArtLibrary
    {
        const string Folder = "CardArt/";

        static readonly Dictionary<string, Sprite> Cache = new();

        public static Sprite Get(string cardDefinitionId)
        {
            if (string.IsNullOrEmpty(cardDefinitionId))
                return null;

            if (Cache.TryGetValue(cardDefinitionId, out var cached) && cached != null)
                return cached;

            var sprite = Resources.Load<Sprite>(Folder + cardDefinitionId);
            Cache[cardDefinitionId] = sprite;
            return sprite;
        }
    }
}
