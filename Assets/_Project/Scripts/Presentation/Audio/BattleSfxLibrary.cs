using System.Collections.Generic;
using UnityEngine;

namespace Grimhand.Presentation.Audio
{
    /// <summary>
    /// 按角色取专属战斗音效：Resources/BattleSfx/&lt;characterId&gt;_&lt;attack|cast|hurt|death&gt;.ogg。
    /// 没有专属音效时返回 null，由调用方回落到通用音效。
    /// </summary>
    public static class BattleSfxLibrary
    {
        static readonly Dictionary<string, AudioClip> Cache = new();

        public static AudioClip Get(string clipName)
        {
            if (string.IsNullOrEmpty(clipName))
                return null;

            if (Cache.TryGetValue(clipName, out var cached))
                return cached;

            var clip = Resources.Load<AudioClip>("BattleSfx/" + clipName);
            Cache[clipName] = clip;
            return clip;
        }

        public static AudioClip ForCharacter(string characterId, string action) =>
            string.IsNullOrEmpty(characterId) ? null : Get($"{NormalizeId(characterId)}_{action}");

        static string NormalizeId(string characterId) =>
            characterId switch
            {
                "char_warrior" => "char_knight",
                "char_pharaoh" => "char_mage",
                "char_demon" => "char_ranger",
                "char_viper_queen" => "char_snake_queen",
                "char_lich" => "char_lich_queen",
                _ => characterId
            };
    }
}
