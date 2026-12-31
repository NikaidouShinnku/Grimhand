using System.Collections.Generic;
using Grimhand.Battle.Rules;
using UnityEngine;

namespace Grimhand.Presentation.Battle
{
    /// <summary>
    /// 怪物变种的局部换色：只改尾巴、翼膜、腰布这类小部位，身体保持原画。
    /// 每种怪物、每种变种各有一张上色图，立绘和圆形头像共用。
    /// </summary>
    public static class MonsterVariantMaterials
    {
        const string Folder = "MonsterVariants/";
        static readonly int VariantTexture = Shader.PropertyToID("_VariantTex");
        static readonly int VariantUv = Shader.PropertyToID("_VariantUv");
        static readonly Vector4 FullUv = new(1f, 1f, 0f, 0f);

        static readonly Dictionary<(string Texture, MonsterVariant Variant), Material> Cache = new();

        /// <summary>圆形头像取自立绘的哪一块（xy 缩放，zw 偏移）。</summary>
        static readonly Dictionary<string, (string Body, Vector4 Uv)> Profiles = new()
        {
            ["card_profile_goblin"] = ("goblin_idle_1024", new Vector4(1.8654f, 1.8654f, -0.4420f, -0.5110f)),
            ["card_profile_slime"] = ("slime_idle_1024", new Vector4(1.8111f, 1.8111f, -0.5779f, -0.6093f)),
            ["card_profile_skeleton"] = ("skeleton_idle_1024", new Vector4(1.2518f, 1.2518f, -0.1274f, -0.0495f)),
            ["card_profile_skeleton2"] = ("skeleton2_idle_1024", new Vector4(1.1956f, 1.1956f, -0.0856f, 0.0205f)),
            ["card_profile_wraith"] = ("wraith_idle_1024", new Vector4(1.4383f, 1.4383f, -0.1933f, -0.1871f)),
            ["card_profile_wraith2"] = ("wraith2_idle_1024", new Vector4(1.2975f, 1.2975f, -0.0789f, -0.1119f)),
            ["card_profile_green_ogre"] = ("green_ogre", new Vector4(1.2250f, 1.2250f, -0.1616f, -0.0724f)),
            ["card_profile_bat_girl"] = ("bat_girl", new Vector4(1.0187f, 1.0187f, -0.0313f, -0.4864f)),
            ["card_profile_skeletonhead"] = ("skeletonhead_idle_1024", new Vector4(3.0632f, 3.0632f, -1.0282f, -1.5730f)),
            ["card_profile_boxer_rat"] = ("boxer_rat", new Vector4(1.8231f, 1.8231f, -0.3037f, -0.5924f)),
            ["card_profile_chained_wraith"] = ("chained_wraith", new Vector4(1.4725f, 1.4725f, -0.2824f, -0.2905f)),
            ["card_profile_gargoyle"] = ("gargoyle", new Vector4(1.6814f, 1.6814f, -0.4913f, -0.4080f)),
            ["card_profile_spider_girl"] = ("spider_girl", new Vector4(1.4383f, 1.4383f, -0.1740f, -0.2466f)),
            ["card_profile_stone_golem"] = ("stone_golem", new Vector4(1.8536f, 1.8536f, -0.4878f, -0.5536f)),
            ["card_profile_seahorse_guard"] = ("seahorse_guard", new Vector4(1.1263f, 1.1263f, -0.1325f, -0.0542f)),
            ["card_profile_jellyfish_caster"] = ("jellyfish_caster", new Vector4(1.1258f, 1.1258f, -0.0487f, -0.0553f)),
            ["card_profile_mermaid_warrior"] = ("mermaid_warrior", new Vector4(1.2393f, 1.2393f, 0.0186f, -0.1437f)),
            ["card_profile_abyss_creature"] = ("abyss_creature", new Vector4(1.6375f, 1.6375f, -0.3764f, -0.3277f)),
            ["card_profile_corrupted_crab"] = ("corrupted_crab", new Vector4(1.6696f, 1.6696f, -0.5147f, -0.5113f)),
            ["card_profile_phantom_captain"] = ("phantom_captain", new Vector4(1.5810f, 1.5810f, -0.3139f, -0.3726f))
        };

        public static string TexturePath(string bodyTexture, MonsterVariant variant) =>
            Folder + bodyTexture + "_" + variant.ToString().ToLowerInvariant();

        /// <summary>普通怪物或没有上色图时返回 null，也就是用默认材质。</summary>
        public static Material Get(MonsterVariant variant, Sprite sprite)
        {
            if (variant == MonsterVariant.None || sprite == null || sprite.texture == null)
                return null;

            var key = (sprite.texture.name, variant);
            if (Cache.TryGetValue(key, out var cached) && cached != null)
                return cached;

            var (body, uv) = Profiles.TryGetValue(key.Item1, out var profile) ? profile : (key.Item1, FullUv);
            var paint = Resources.Load<Texture2D>(TexturePath(body, variant));
            var source = Resources.Load<Material>("UI_GrimhandVariant");
            if (paint == null || source == null)
                return null;

            var material = new Material(source)
            {
                name = "Variant_" + key.Item1 + "_" + variant,
                hideFlags = HideFlags.HideAndDontSave
            };
            material.SetTexture(VariantTexture, paint);
            material.SetVector(VariantUv, uv);
            Cache[key] = material;
            return material;
        }

        public static Color NameColor(MonsterVariant variant) =>
            variant switch
            {
                MonsterVariant.None => Color.white,
                MonsterVariant.Flame => new Color(0.94f, 0.55f, 0.36f),
                MonsterVariant.Frost => new Color(0.62f, 0.82f, 0.94f),
                MonsterVariant.Venom => new Color(0.68f, 0.82f, 0.44f),
                MonsterVariant.Gold => new Color(0.94f, 0.76f, 0.38f),
                MonsterVariant.Stone => new Color(0.74f, 0.72f, 0.68f),
                _ => new Color(0.72f, 0.58f, 0.90f)
            };
    }
}
