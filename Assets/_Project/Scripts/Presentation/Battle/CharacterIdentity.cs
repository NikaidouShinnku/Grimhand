using System.Collections.Generic;
using Grimhand.Expedition;
using UnityEngine;

namespace Grimhand.Presentation.Battle
{
    /// <summary>
    /// 角色识别色与名字：卡牌归属、行动条、立绘高亮统一从这里取，保证“谁出的牌”一眼可辨。
    /// 与 Tools/ContentPipeline/card_art 的卡图底色一致。
    /// </summary>
    public static class CharacterIdentity
    {
        static readonly Color EnemyColor = new(0.60f, 0.13f, 0.14f, 1f);

        static readonly Dictionary<string, Color> Colors = new()
        {
            [TalentCatalog.KnightId] = new Color32(46, 104, 188, 255),
            [TalentCatalog.MageId] = new Color32(196, 138, 26, 255),
            [TalentCatalog.RangerId] = new Color32(178, 28, 62, 255),
            [TalentCatalog.SnakeQueenId] = new Color32(124, 62, 190, 255),
            [TalentCatalog.LichQueenId] = new Color32(18, 146, 130, 255),
            [TalentCatalog.BerserkerId] = new Color32(208, 88, 22, 255)
        };

        static Sprite _disc;

        public static bool IsHero(string characterId) => !string.IsNullOrEmpty(HeroName(characterId));

        public static string HeroName(string characterId) =>
            CharacterDisplayNames.Get(Normalize(characterId));

        public static Color ColorOf(string characterId) =>
            Colors.TryGetValue(Normalize(characterId), out var color) ? color : EnemyColor;

        static string Normalize(string characterId) =>
            characterId switch
            {
                "char_warrior" => TalentCatalog.KnightId,
                "char_pharaoh" => TalentCatalog.MageId,
                "char_demon" => TalentCatalog.RangerId,
                "char_viper_queen" => TalentCatalog.SnakeQueenId,
                "char_lich" => TalentCatalog.LichQueenId,
                _ => characterId ?? ""
            };

        /// <summary>头像底盘：深色描边的像素圆，染成角色色。</summary>
        public static Sprite Disc
        {
            get
            {
                if (_disc != null)
                    return _disc;

                const int size = 40;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    hideFlags = HideFlags.HideAndDontSave
                };
                var pixels = new Color32[size * size];
                for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var dx = x - (size - 1) * 0.5f;
                    var dy = y - (size - 1) * 0.5f;
                    var d = Mathf.Sqrt(dx * dx + dy * dy);
                    byte light = d > 18.2f ? (byte)40 : d > 15.6f ? (byte)255 : (byte)150;
                    pixels[y * size + x] = new Color32(light, light, light, d <= 19.8f ? (byte)255 : (byte)0);
                }

                texture.SetPixels32(pixels);
                texture.Apply();
                _disc = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
                _disc.hideFlags = HideFlags.HideAndDontSave;
                return _disc;
            }
        }
    }
}
