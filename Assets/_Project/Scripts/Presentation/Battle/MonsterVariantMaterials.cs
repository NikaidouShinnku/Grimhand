using System.Collections.Generic;
using Grimhand.Battle.Rules;
using UnityEngine;

namespace Grimhand.Presentation.Battle
{
    /// <summary>怪物变种的重新上色材质；同一种变种在立绘、头像、卡牌上用同一份。</summary>
    public static class MonsterVariantMaterials
    {
        static readonly int HighColor = Shader.PropertyToID("_HighColor");
        static readonly int MidColor = Shader.PropertyToID("_MidColor");
        static readonly int LowColor = Shader.PropertyToID("_LowColor");
        static readonly int Strength = Shader.PropertyToID("_Strength");
        static readonly int Pulse = Shader.PropertyToID("_Pulse");

        static readonly Dictionary<MonsterVariant, Material> Cache = new();

        /// <summary>普通怪物返回 null，也就是用默认材质。</summary>
        public static Material Get(MonsterVariant variant)
        {
            if (variant == MonsterVariant.None)
                return null;
            if (Cache.TryGetValue(variant, out var cached) && cached != null)
                return cached;

            var source = Resources.Load<Material>("UI_GrimhandVariant");
            if (source == null)
                return null;

            var (high, mid, low, strength, pulse) = Tones(variant);
            var material = new Material(source) { name = "Variant_" + variant, hideFlags = HideFlags.HideAndDontSave };
            // 着色在 gamma 空间里做，颜色按原值传入
            material.SetVector(HighColor, high);
            material.SetVector(MidColor, mid);
            material.SetVector(LowColor, low);
            material.SetFloat(Strength, strength);
            material.SetFloat(Pulse, pulse);
            Cache[variant] = material;
            return material;
        }

        public static Color NameColor(MonsterVariant variant)
        {
            if (variant == MonsterVariant.None)
                return Color.white;

            Color color = Tones(variant).Mid;
            color.a = 1f;
            return Color.Lerp(color, Color.white, 0.35f);
        }

        static (Vector4 High, Vector4 Mid, Vector4 Low, float Strength, float Pulse) Tones(MonsterVariant variant) =>
            variant switch
            {
                MonsterVariant.Flame => (Rgb(255, 198, 98), Rgb(206, 54, 30), Rgb(60, 8, 36), 0.84f, 0.16f),
                MonsterVariant.Frost => (Rgb(226, 250, 255), Rgb(84, 158, 222), Rgb(20, 28, 92), 0.80f, 0.05f),
                MonsterVariant.Venom => (Rgb(228, 250, 140), Rgb(92, 176, 54), Rgb(14, 40, 46), 0.80f, 0.10f),
                MonsterVariant.Gold => (Rgb(255, 242, 176), Rgb(214, 146, 40), Rgb(84, 34, 22), 0.84f, 0.20f),
                MonsterVariant.Stone => (Rgb(226, 218, 204), Rgb(132, 126, 120), Rgb(36, 36, 50), 0.88f, 0.00f),
                _ => (Rgb(236, 186, 255), Rgb(118, 62, 198), Rgb(20, 8, 48), 0.82f, 0.12f)
            };

        static Vector4 Rgb(int r, int g, int b) => new(r / 255f, g / 255f, b / 255f, 1f);
    }
}
