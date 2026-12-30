using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    /// <summary>命中 / 格挡 / 治疗时迸出的像素碎屑，与像素立绘同一种颗粒感。</summary>
    public sealed class BattleHitBurst : MonoBehaviour
    {
        struct Shard
        {
            public RectTransform Rect;
            public Image Image;
            public Vector2 Velocity;
            public float Spin;
        }

        const float Lifetime = 0.55f;

        Shard[] _shards;
        float _gravity;
        float _age;

        public static void Spawn(RectTransform parent, Vector2 localPosition, Color color, int count, bool rising)
        {
            if (parent == null || count <= 0 || !parent.gameObject.activeInHierarchy)
                return;

            var go = new GameObject("HitBurst", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.zero;
            rt.anchoredPosition = localPosition;

            var burst = go.AddComponent<BattleHitBurst>();
            burst._gravity = rising ? 60f : -620f;
            burst._shards = new Shard[count];
            for (var i = 0; i < count; i++)
            {
                var shardGo = new GameObject("Shard", typeof(RectTransform), typeof(Image));
                shardGo.transform.SetParent(go.transform, false);
                var shardRt = shardGo.GetComponent<RectTransform>();
                var size = Random.value < 0.35f ? 8f : 5f;
                shardRt.sizeDelta = new Vector2(size, size);
                shardRt.anchoredPosition = Random.insideUnitCircle * 14f;
                var image = shardGo.GetComponent<Image>();
                image.raycastTarget = false;
                image.color = Color.Lerp(color, Color.white, Random.value * 0.45f);

                var angle = rising ? Random.Range(60f, 120f) : Random.Range(20f, 160f);
                var speed = rising ? Random.Range(40f, 120f) : Random.Range(130f, 330f);
                burst._shards[i] = new Shard
                {
                    Rect = shardRt,
                    Image = image,
                    Velocity = Quaternion.Euler(0f, 0f, angle) * Vector2.right * speed,
                    Spin = Random.Range(-420f, 420f)
                };
            }
        }

        void OnDisable() => Destroy(gameObject);

        void Update()
        {
            var delta = Time.deltaTime * BattlePresentationSpeed.Multiplier;
            _age += delta;
            if (_age >= Lifetime || _shards == null)
            {
                Destroy(gameObject);
                return;
            }

            var alpha = Mathf.Clamp01((Lifetime - _age) / (Lifetime * 0.45f));
            for (var i = 0; i < _shards.Length; i++)
            {
                var shard = _shards[i];
                shard.Velocity += new Vector2(0f, _gravity * delta);
                shard.Rect.anchoredPosition += shard.Velocity * delta;
                shard.Rect.Rotate(0f, 0f, shard.Spin * delta);
                var color = shard.Image.color;
                color.a = alpha;
                shard.Image.color = color;
                _shards[i] = shard;
            }
        }
    }
}
