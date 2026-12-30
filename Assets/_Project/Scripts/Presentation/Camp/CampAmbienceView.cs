using System.Collections.Generic;
using Grimhand.Content;
using Grimhand.Expedition.Model;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Camp
{
    /// <summary>
    /// 营地动态氛围：会烧的篝火与祭坛鬼火、火星、灯火明灭、传送门脉动、星空、炊烟，
    /// 以及围在篝火旁的当前编队。全部是像素风小图，盖在背景之上、建筑热区之下，不拦截点击。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CampAmbienceView : MonoBehaviour
    {
        const float FireStepSeconds = 0.075f;

        sealed class PixelFire
        {
            public int Width;
            public int Height;
            public byte[] Heat;
            public Color32[] Pixels;
            public Color32[] Palette;
            public Texture2D Texture;
            public Image Glow;
            public Color GlowColor;
        }

        sealed class Particle
        {
            public RectTransform Rect;
            public Image Image;
            public Vector2 Position;
            public Vector2 Velocity;
            public float Age;
            public float Life;
        }

        sealed class Emitter
        {
            public Vector2 Origin;
            public Vector2 Spread;
            public Vector2 Velocity;
            public Vector2 VelocityJitter;
            public float Life;
            public float Sway;
            public Color From;
            public Color To;
            public float SizeFrom;
            public float SizeTo;
            public readonly List<Particle> Particles = new();
        }

        sealed class Flicker
        {
            public Image Image;
            public Color Color;
            public float Speed;
            public float Depth;
            public float Seed;
        }

        readonly List<PixelFire> _fires = new();
        readonly List<Emitter> _emitters = new();
        readonly List<Flicker> _flickers = new();
        readonly List<GameObject> _heroes = new();
        RectTransform _root;
        RectTransform _heroRoot;
        Sprite _glow;
        Sprite _dot;
        Image _shootingStar;
        float _nextFireStep;
        float _nextShootingStar = 6f;
        float _shootingStarAge = 10f;
        string _heroKey = "";

        public static CampAmbienceView Create(Transform parent)
        {
            var go = CampUiRuntime.CreateRect("CampAmbience", parent);
            CampUiRuntime.StretchFull(go.GetComponent<RectTransform>());
            var view = go.AddComponent<CampAmbienceView>();
            view._root = go.GetComponent<RectTransform>();
            view.Build();
            return view;
        }

        void Build()
        {
            _glow = BuildGlowSprite();
            _dot = BuildDotSprite();
            BuildStars();
            AddGlow(new Vector2(0.748f, 0.862f), 190f, new Color(0.62f, 0.76f, 1f, 0.16f), 0.5f, 0.25f);

            // 灯火与窗光
            AddGlow(new Vector2(0.181f, 0.442f), 130f, new Color(1f, 0.62f, 0.22f, 0.34f), 5.5f, 0.35f);
            AddGlow(new Vector2(0.692f, 0.352f), 120f, new Color(1f, 0.58f, 0.2f, 0.34f), 4.7f, 0.35f);
            AddGlow(new Vector2(0.927f, 0.405f), 170f, new Color(1f, 0.52f, 0.16f, 0.22f), 2.1f, 0.3f);

            // 传送门
            AddGlow(new Vector2(0.4515f, 0.42f), 330f, new Color(0.55f, 0.2f, 1f, 0.34f), 1.5f, 0.5f);
            AddGlow(new Vector2(0.4515f, 0.42f), 150f, new Color(0.8f, 0.55f, 1f, 0.36f), 9f, 0.75f);
            AddEmitter(new Emitter
            {
                Origin = new Vector2(0.4515f, 0.36f), Spread = new Vector2(48f, 60f),
                Velocity = new Vector2(0f, 26f), VelocityJitter = new Vector2(14f, 14f),
                Life = 2.6f, Sway = 16f, SizeFrom = 6f, SizeTo = 3f,
                From = new Color(0.86f, 0.6f, 1f, 0.95f), To = new Color(0.45f, 0.15f, 1f, 0f)
            }, 14);

            // 祭坛鬼火
            AddGlow(new Vector2(0.302f, 0.52f), 260f, new Color(0.42f, 1f, 0.22f, 0.3f), 4.2f, 0.4f);
            AddFire(new Vector2(0.298f, 0.430f), new Vector2(100f, 128f), 24, 30, GreenPalette());
            AddEmitter(new Emitter
            {
                Origin = new Vector2(0.302f, 0.52f), Spread = new Vector2(26f, 8f),
                Velocity = new Vector2(0f, 52f), VelocityJitter = new Vector2(10f, 18f),
                Life = 1.9f, Sway = 12f, SizeFrom = 5f, SizeTo = 3f,
                From = new Color(0.85f, 1f, 0.45f, 1f), To = new Color(0.2f, 0.9f, 0.2f, 0f)
            }, 7);

            // 炊烟
            AddEmitter(new Emitter
            {
                Origin = new Vector2(0.8595f, 0.735f), Spread = new Vector2(6f, 2f),
                Velocity = new Vector2(9f, 26f), VelocityJitter = new Vector2(5f, 6f),
                Life = 6f, Sway = 9f, SizeFrom = 14f, SizeTo = 56f,
                From = new Color(0.62f, 0.68f, 0.78f, 0.26f), To = new Color(0.5f, 0.56f, 0.68f, 0f)
            }, 8, soft: true);

            // 篝火光先铺，再放人，最后是火焰本体，让角色被火光照到
            AddGlow(new Vector2(0.4495f, 0.17f), 900f, new Color(1f, 0.46f, 0.12f, 0.24f), 3.1f, 0.35f);
            var heroGo = CampUiRuntime.CreateRect("Heroes", _root);
            _heroRoot = heroGo.GetComponent<RectTransform>();
            CampUiRuntime.StretchFull(_heroRoot);
            AddGlow(new Vector2(0.4495f, 0.19f), 330f, new Color(1f, 0.6f, 0.2f, 0.42f), 6.3f, 0.4f);
            AddFire(new Vector2(0.4495f, 0.142f), new Vector2(188f, 208f), 34, 38, OrangePalette());
            AddEmitter(new Emitter
            {
                Origin = new Vector2(0.4495f, 0.21f), Spread = new Vector2(52f, 16f),
                Velocity = new Vector2(4f, 92f), VelocityJitter = new Vector2(24f, 38f),
                Life = 2.7f, Sway = 26f, SizeFrom = 6f, SizeTo = 3f,
                From = new Color(1f, 0.88f, 0.45f, 1f), To = new Color(1f, 0.26f, 0.06f, 0f)
            }, 22);
        }

        /// <summary>当前编队围坐篝火；换人后自动更新。</summary>
        public void SetHeroes(CampRosterState roster, CharacterVisualCatalogSO visuals)
        {
            var key = "";
            if (roster != null)
            {
                foreach (var member in roster.Members)
                    key += (member?.CharacterDefinitionId ?? "") + "|";
            }

            if (key == _heroKey || visuals == null || _heroRoot == null)
                return;

            _heroKey = key;
            foreach (var hero in _heroes)
            {
                if (hero != null)
                    Destroy(hero);
            }

            _heroes.Clear();
            if (roster == null)
                return;

            // 原画朝右：左侧两人直接看向篝火，右侧一人水平翻转
            var spots = new[]
            {
                (new Vector2(0.612f, 0.085f), -1f), (new Vector2(0.335f, 0.065f), 1f), (new Vector2(0.255f, 0.105f), 1f)
            };
            for (var i = 0; i < roster.Members.Count && i < spots.Length; i++)
            {
                var characterId = roster.Members[i]?.CharacterDefinitionId;
                if (string.IsNullOrEmpty(characterId))
                    continue;

                AddHero(characterId, visuals, spots[i].Item1, spots[i].Item2);
            }
        }

        void AddHero(string characterId, CharacterVisualCatalogSO visuals, Vector2 anchor, float facing)
        {
            var holder = CampUiRuntime.CreateRect("Hero_" + characterId, _heroRoot);
            Place(holder.GetComponent<RectTransform>(), anchor, new Vector2(200f, 200f), new Vector2(0.5f, 0f));
            _heroes.Add(holder);

            var shadow = CampUiRuntime.CreateImage("Shadow", holder.transform, new Color(0f, 0f, 0f, 0.5f));
            shadow.sprite = _glow;
            shadow.raycastTarget = false;
            Place(shadow.rectTransform, new Vector2(0.5f, 0f), new Vector2(150f, 34f), new Vector2(0.5f, 0.35f));

            var portrait = CampUiRuntime.CreateImage("Portrait", holder.transform, Color.white);
            portrait.raycastTarget = false;
            CampUiRuntime.StretchFull(portrait.rectTransform);
            portrait.rectTransform.pivot = new Vector2(0.5f, 0f);
            portrait.gameObject.AddComponent<CampIdlePortraitAnimator>().Bind(portrait, visuals, characterId);
            portrait.color = new Color(0.94f, 0.80f, 0.70f, 1f);
            portrait.rectTransform.localScale = new Vector3(facing, 1f, 1f);
        }

        void Update()
        {
            var time = Time.unscaledTime;
            var delta = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            foreach (var flicker in _flickers)
            {
                var noise = Mathf.PerlinNoise(time * flicker.Speed, flicker.Seed);
                var color = flicker.Color;
                color.a *= 1f - flicker.Depth * (1f - noise) * 1.4f;
                flicker.Image.color = color;
            }

            if (time >= _nextFireStep)
            {
                _nextFireStep = time + FireStepSeconds;
                foreach (var fire in _fires)
                    StepFire(fire);
            }

            foreach (var emitter in _emitters)
                StepEmitter(emitter, delta, time);
            StepShootingStar(delta);
        }

        // ---------- 火焰：自底向上的热量扩散，直接画成像素 ----------

        void AddFire(Vector2 anchor, Vector2 size, int width, int height, Color32[] palette)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var go = CampUiRuntime.CreateRect("Fire", _root);
            var raw = go.AddComponent<RawImage>();
            raw.texture = texture;
            raw.raycastTarget = false;
            Place(raw.rectTransform, anchor, size, new Vector2(0.5f, 0f));
            var fire = new PixelFire
            {
                Width = width,
                Height = height,
                Heat = new byte[width * height],
                Pixels = new Color32[width * height],
                Palette = palette,
                Texture = texture
            };
            _fires.Add(fire);
            for (var i = 0; i < 40; i++)
                StepFire(fire);
        }

        static void StepFire(PixelFire fire)
        {
            var w = fire.Width;
            var max = fire.Palette.Length - 1;
            var center = (w - 1) * 0.5f;
            for (var x = 0; x < w; x++)
            {
                // 火堆中间旺、两侧弱，并带随机跳动
                var edge = Mathf.Abs(x - center) / center;
                var strength = Mathf.Clamp01(1.12f - edge * edge * 1.35f) * Random.Range(0.72f, 1f);
                fire.Heat[x] = (byte)Mathf.RoundToInt(edge > 0.86f ? 0f : max * strength);
            }

            for (var y = fire.Height - 1; y >= 1; y--)
            for (var x = 0; x < w; x++)
            {
                var drift = Random.Range(-1, 2);
                var sourceX = Mathf.Clamp(x + drift, 0, w - 1);
                var edge = Mathf.Abs(x - center) / center;
                var cooling = Random.Range(0, 3) + (edge > 0.45f && Random.value < edge * 0.8f ? 1 : 0);
                var heat = fire.Heat[(y - 1) * w + sourceX] - cooling;
                fire.Heat[y * w + x] = (byte)Mathf.Max(0, heat);
            }

            for (var i = 0; i < fire.Pixels.Length; i++)
                fire.Pixels[i] = fire.Palette[Mathf.Min(max, fire.Heat[i])];
            fire.Texture.SetPixels32(fire.Pixels);
            fire.Texture.Apply(false);
        }

        static Color32[] OrangePalette() => BuildPalette(
            new Color(0.30f, 0.04f, 0.02f), new Color(0.80f, 0.16f, 0.03f), new Color(1f, 0.46f, 0.06f),
            new Color(1f, 0.78f, 0.22f), new Color(1f, 0.97f, 0.76f));

        static Color32[] GreenPalette() => BuildPalette(
            new Color(0.03f, 0.18f, 0.04f), new Color(0.10f, 0.48f, 0.08f), new Color(0.32f, 0.82f, 0.12f),
            new Color(0.70f, 1f, 0.28f), new Color(0.96f, 1f, 0.78f));

        static Color32[] BuildPalette(params Color[] stops)
        {
            const int steps = 30;
            var palette = new Color32[steps];
            for (var i = 0; i < steps; i++)
            {
                if (i < 4)
                {
                    palette[i] = new Color32(0, 0, 0, 0);
                    continue;
                }

                // 分级取色，保留像素画的色阶感
                var t = Mathf.Floor((i - 4) / (float)(steps - 4) * 9f) / 9f * (stops.Length - 1);
                var index = Mathf.Min(stops.Length - 2, Mathf.FloorToInt(t));
                var color = Color.Lerp(stops[index], stops[index + 1], t - index);
                color.a = i < 7 ? 0.55f : 0.96f;
                palette[i] = color;
            }

            return palette;
        }

        // ---------- 粒子 ----------

        void AddEmitter(Emitter emitter, int count, bool soft = false)
        {
            for (var i = 0; i < count; i++)
            {
                var image = CampUiRuntime.CreateImage("Mote", _root, Color.clear);
                image.sprite = soft ? _glow : _dot;
                image.raycastTarget = false;
                var particle = new Particle { Image = image, Rect = image.rectTransform };
                Place(particle.Rect, emitter.Origin, Vector2.one * emitter.SizeFrom, new Vector2(0.5f, 0.5f));
                Respawn(emitter, particle);
                particle.Age = Random.value * particle.Life;
                emitter.Particles.Add(particle);
            }

            _emitters.Add(emitter);
        }

        static void Respawn(Emitter emitter, Particle particle)
        {
            particle.Position = new Vector2(
                Random.Range(-emitter.Spread.x, emitter.Spread.x),
                Random.Range(-emitter.Spread.y, emitter.Spread.y));
            particle.Velocity = emitter.Velocity + new Vector2(
                Random.Range(-emitter.VelocityJitter.x, emitter.VelocityJitter.x),
                Random.Range(-emitter.VelocityJitter.y, emitter.VelocityJitter.y));
            particle.Life = emitter.Life * Random.Range(0.6f, 1.2f);
            particle.Age = 0f;
        }

        static void StepEmitter(Emitter emitter, float delta, float time)
        {
            for (var i = 0; i < emitter.Particles.Count; i++)
            {
                var particle = emitter.Particles[i];
                particle.Age += delta;
                if (particle.Age >= particle.Life)
                    Respawn(emitter, particle);

                var t = particle.Age / particle.Life;
                var position = particle.Position + particle.Velocity * particle.Age;
                position.x += Mathf.Sin(time * 2.1f + i * 1.7f) * emitter.Sway * t;
                particle.Rect.anchoredPosition = position;
                particle.Rect.sizeDelta = Vector2.one * Mathf.Lerp(emitter.SizeFrom, emitter.SizeTo, t);
                var color = Color.Lerp(emitter.From, emitter.To, t);
                color.a *= Mathf.Clamp01(t * 8f);
                particle.Image.color = color;
            }
        }

        // ---------- 天空 ----------

        void BuildStars()
        {
            var random = new System.Random(11);
            for (var i = 0; i < 34; i++)
            {
                var anchor = new Vector2((float)random.NextDouble(), 0.72f + (float)random.NextDouble() * 0.17f);
                var size = random.Next(4) == 0 ? 4f : 2.5f;
                var star = CampUiRuntime.CreateImage("Star", _root, Color.white);
                star.sprite = _dot;
                star.raycastTarget = false;
                Place(star.rectTransform, anchor, Vector2.one * size, new Vector2(0.5f, 0.5f));
                _flickers.Add(new Flicker
                {
                    Image = star,
                    Color = new Color(0.78f, 0.87f, 1f, 0.85f),
                    Speed = 0.5f + (float)random.NextDouble() * 1.3f,
                    Depth = 0.7f,
                    Seed = i * 3.7f
                });
            }

            _shootingStar = CampUiRuntime.CreateImage("ShootingStar", _root, Color.clear);
            _shootingStar.sprite = _glow;
            _shootingStar.raycastTarget = false;
            Place(_shootingStar.rectTransform, new Vector2(0.3f, 0.88f), new Vector2(120f, 5f), new Vector2(1f, 0.5f));
            _shootingStar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -18f);
        }

        void StepShootingStar(float delta)
        {
            _nextShootingStar -= delta;
            if (_nextShootingStar <= 0f)
            {
                _nextShootingStar = Random.Range(14f, 30f);
                _shootingStarAge = 0f;
                var anchor = new Vector2(Random.Range(0.12f, 0.5f), Random.Range(0.84f, 0.89f));
                _shootingStar.rectTransform.anchorMin = _shootingStar.rectTransform.anchorMax = anchor;
            }

            _shootingStarAge += delta;
            var t = _shootingStarAge / 0.7f;
            _shootingStar.color = new Color(0.86f, 0.93f, 1f, t < 1f ? Mathf.Sin(t * Mathf.PI) * 0.9f : 0f);
            _shootingStar.rectTransform.anchoredPosition = new Vector2(360f * t, -117f * t);
        }

        // ---------- 基础素材 ----------

        void AddGlow(Vector2 anchor, float size, Color color, float speed, float depth)
        {
            var image = CampUiRuntime.CreateImage("Glow", _root, color);
            image.sprite = _glow;
            image.raycastTarget = false;
            Place(image.rectTransform, anchor, Vector2.one * size, new Vector2(0.5f, 0.5f));
            _flickers.Add(new Flicker
            {
                Image = image, Color = color, Speed = speed, Depth = depth, Seed = _flickers.Count * 5.3f
            });
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 size, Vector2 pivot)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;
        }

        static Sprite BuildGlowSprite()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var dx = (x + 0.5f) / size * 2f - 1f;
                var dy = (y + 0.5f) / size * 2f - 1f;
                var falloff = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(falloff * falloff * 255f));
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return ToSprite(texture);
        }

        static Sprite BuildDotSprite()
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixel(0, 0, Color.white);
            texture.Apply();
            return ToSprite(texture);
        }

        static Sprite ToSprite(Texture2D texture)
        {
            var sprite = Sprite.Create(
                texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        void OnDestroy()
        {
            foreach (var fire in _fires)
                Destroy(fire.Texture);
            if (_glow != null)
                Destroy(_glow.texture);
            if (_dot != null)
                Destroy(_dot.texture);
        }
    }
}
