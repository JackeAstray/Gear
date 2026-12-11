using UnityEngine;
using UnityEngine.UI;

namespace Gear.Utilities.UI.Widgets
{
    /// <summary>
    /// 单 Graphic 的曲面变形：按水平圆柱把顶点向外收，形成“曲屏/弧形面板”的观感。
    /// 只改顶点，不改布局、材质或 EventSystem；文字/图片/ImageEx 都可共享同一套参数。
    /// </summary>
    [AddComponentMenu("UI/Gear/Curved Graphic")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Graphic))]
    public sealed class GearCurvedGraphic : BaseMeshEffect
    {
        [SerializeField, Min(1f)] private float radius = 800f;
        [SerializeField] private float depth;
        [SerializeField] private Vector2 centerOffset;
        [SerializeField, Range(-90f, 90f)] private float maxAngle = 70f;

        public float Radius
        {
            get => radius;
            set { radius = Mathf.Max(1f, value); if (graphic != null) graphic.SetVerticesDirty(); }
        }

        public float Depth
        {
            get => depth;
            set { depth = value; if (graphic != null) graphic.SetVerticesDirty(); }
        }

        public Vector2 CenterOffset
        {
            get => centerOffset;
            set { centerOffset = value; if (graphic != null) graphic.SetVerticesDirty(); }
        }

        public float MaxAngle
        {
            get => maxAngle;
            set { maxAngle = Mathf.Clamp(value, -90f, 90f); if (graphic != null) graphic.SetVerticesDirty(); }
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (vh == null || !IsActive()) return;

            Graphic target = GetComponent<Graphic>();
            if (target == null) return;

            Rect rect = target.rectTransform.rect;
            UIVertex vertex = default;
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref vertex, i);
                vertex.position = CurveVertex(vertex.position, rect, radius, depth, centerOffset, maxAngle);
                vh.SetUIVertex(vertex, i);
            }
        }

        /// <summary>把一个顶点按水平圆柱收拢；纯函数，便于 EditMode 测试。</summary>
        public static Vector3 CurveVertex(Vector3 local, Rect rect, float radius, float depth,
            Vector2 centerOffset, float maxAngle)
        {
            if (radius <= 0.0001f || rect.width <= 0.0001f || rect.height <= 0.0001f) return local;

            float centerX = rect.center.x + centerOffset.x;
            float centerY = rect.center.y + centerOffset.y;
            float angle = (local.x - centerX) / radius;
            float limit = maxAngle * Mathf.Deg2Rad;
            angle = Mathf.Clamp(angle, -limit, limit);

            float cos = Mathf.Cos(angle);
            float x = centerX + radius * Mathf.Sin(angle);
            float y = centerY + (local.y - centerY) * cos;
            float z = local.z - depth * (1f - cos);
            return new Vector3(x, y, z);
        }
    }

    /// <summary>
    /// 曲面画布控制器：给子节点里的 Graphic 批量挂/更新 <see cref="GearCurvedGraphic"/>。
    /// 只在 Play Mode 自动挂载，避免在编辑器里悄悄改预制体；编辑器里可以手动加单点效果。
    /// </summary>
    [AddComponentMenu("UI/Gear/Curved Canvas")]
    [DisallowMultipleComponent]
    public sealed class GearCurvedCanvas : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float radius = 800f;
        [SerializeField] private float depth;
        [SerializeField] private Vector2 centerOffset;
        [SerializeField, Range(-90f, 90f)] private float maxAngle = 70f;
        [SerializeField] private bool includeInactive = true;

        public float Radius
        {
            get => radius;
            set { radius = Mathf.Max(1f, value); Apply(); }
        }

        private void OnEnable()
        {
            if (Application.isPlaying) Apply();
        }

        private void OnTransformChildrenChanged()
        {
            if (Application.isPlaying) Apply();
        }

        /// <summary>给所有子 Graphic 挂上/更新曲面效果。</summary>
        public void Apply()
        {
            Graphic[] graphics = GetComponentsInChildren<Graphic>(includeInactive);
            for (int i = 0; i < graphics.Length; i++)
            {
                Graphic graphic = graphics[i];
                if (graphic == null) continue;

                GearCurvedGraphic effect = graphic.GetComponent<GearCurvedGraphic>();
                if (effect == null) effect = graphic.gameObject.AddComponent<GearCurvedGraphic>();

                effect.Radius = radius;
                effect.Depth = depth;
                effect.CenterOffset = centerOffset;
                effect.MaxAngle = maxAngle;
            }
        }
    }
}
