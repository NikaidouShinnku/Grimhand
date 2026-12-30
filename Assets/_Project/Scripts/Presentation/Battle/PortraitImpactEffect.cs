using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    /// <summary>
    /// 立绘的位移 / 挤压 / 呼吸全部在顶点上做，不改 RectTransform，
    /// 因此不会和槽位布局、归位、点击判定互相打架。
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class PortraitImpactEffect : BaseMeshEffect
    {
        const float BreathAmplitude = 0.012f;
        const float BreathSpeed = 2.1f;

        float _breathPhase;
        float _shakeTime;
        float _shakeDuration;
        float _shakeStrength;
        float _knockback;
        float _lunge;
        float _lungeDirection;
        float _lungeTime = 1f;
        float _collapse;

        /// <summary>站着不动时轻微起伏，让单帧立绘也有生气。</summary>
        public bool Breathing { get; set; } = true;

        protected override void Awake()
        {
            base.Awake();
            _breathPhase = Random.value * Mathf.PI * 2f;
        }

        public void Hit(float strength, float knockbackDirection)
        {
            _shakeStrength = strength;
            _shakeDuration = 0.28f;
            _shakeTime = 0f;
            _knockback = knockbackDirection * strength * 1.6f;
        }

        public void Lunge(float direction, float distance)
        {
            _lungeDirection = direction;
            _lunge = distance;
            _lungeTime = 0f;
        }

        /// <summary>0 = 站立，1 = 完全倒下。</summary>
        public void SetCollapse(float value)
        {
            _collapse = Mathf.Clamp01(value);
            Dirty();
        }

        public void ResetMotion()
        {
            _shakeDuration = 0f;
            _knockback = 0f;
            _lungeTime = 1f;
            _collapse = 0f;
            Dirty();
        }

        void Dirty()
        {
            if (graphic != null)
                graphic.SetVerticesDirty();
        }

        void Update()
        {
            var delta = Time.deltaTime * BattlePresentationSpeed.Multiplier;
            _shakeTime += delta;
            if (_lungeTime < 1f)
                _lungeTime = Mathf.Min(1f, _lungeTime + delta / 0.26f);
            if (IsActive())
                Dirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0)
                return;

            var offset = Vector2.zero;
            if (_shakeTime < _shakeDuration)
            {
                var k = 1f - _shakeTime / _shakeDuration;
                offset.x += Mathf.Sin(_shakeTime * 85f) * _shakeStrength * k + _knockback * k * k;
                offset.y += Mathf.Sin(_shakeTime * 61f) * _shakeStrength * 0.35f * k;
            }

            if (_lungeTime < 1f)
            {
                // 前 30% 快速冲出，剩下的时间收回
                var k = _lungeTime < 0.3f ? _lungeTime / 0.3f : 1f - (_lungeTime - 0.3f) / 0.7f;
                offset.x += _lungeDirection * _lunge * Mathf.SmoothStep(0f, 1f, k);
            }

            var rect = graphic.rectTransform.rect;
            var bottom = rect.yMin;
            var centerX = rect.center.x;
            var scaleY = 1f;
            var scaleX = 1f;
            if (Breathing && _collapse <= 0f)
            {
                var breath = Mathf.Sin(Time.time * BreathSpeed + _breathPhase) * BreathAmplitude;
                scaleY += breath;
                scaleX -= breath * 0.5f;
            }

            scaleY *= 1f - _collapse * 0.55f;
            scaleX *= 1f + _collapse * 0.18f;

            var vertex = new UIVertex();
            for (var i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref vertex, i);
                var p = vertex.position;
                p.x = centerX + (p.x - centerX) * scaleX + offset.x;
                p.y = bottom + (p.y - bottom) * scaleY + offset.y;
                vertex.position = p;
                vh.SetUIVertex(vertex, i);
            }
        }
    }
}
