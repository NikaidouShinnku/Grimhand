using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    /// <summary>地图连线：一次网格画完所有虚线，避免每个虚线点一个 GameObject。</summary>
    public sealed class ExpeditionMapPathGraphic : MaskableGraphic
    {
        public struct Path
        {
            public Vector2 From;
            public Vector2 To;
            public Color Color;
            public float Size;
        }

        const float DotGap = 17f;
        const float FlowSpeed = 26f;

        /// <summary>虚线沿行进方向流动，用于指向当前可选的节点。</summary>
        public bool Flowing { get; set; }

        readonly List<Path> _paths = new();

        public void SetPaths(IReadOnlyList<Path> paths)
        {
            _paths.Clear();
            if (paths != null)
                _paths.AddRange(paths);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            foreach (var path in _paths)
            {
                var delta = path.To - path.From;
                var length = delta.magnitude;
                if (length < 1f)
                    continue;

                var normal = new Vector2(-delta.y, delta.x) / length;
                var start = Flowing ? Mathf.Repeat(Time.unscaledTime * FlowSpeed, DotGap) : 0f;
                for (var distance = start; distance <= length; distance += DotGap)
                {
                    var t = distance / length;
                    // 轻微弯曲，路线看起来像手绘的行军线
                    var center = Vector2.Lerp(path.From, path.To, t)
                                 + normal * Mathf.Sin(t * Mathf.PI) * length * 0.05f;
                    AddQuad(vh, center + new Vector2(1.5f, -2f), path.Size + 2f, new Color(0f, 0f, 0f, path.Color.a * 0.7f));
                    AddQuad(vh, center, path.Size, path.Color);
                }
            }
        }

        void Update()
        {
            if (Flowing && _paths.Count > 0)
                SetVerticesDirty();
        }

        static void AddQuad(VertexHelper vh, Vector2 center, float size, Color32 color)
        {
            var h = size * 0.5f;
            var start = vh.currentVertCount;
            vh.AddVert(new Vector3(center.x - h, center.y - h), color, Vector2.zero);
            vh.AddVert(new Vector3(center.x - h, center.y + h), color, Vector2.up);
            vh.AddVert(new Vector3(center.x + h, center.y + h), color, Vector2.one);
            vh.AddVert(new Vector3(center.x + h, center.y - h), color, Vector2.right);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
