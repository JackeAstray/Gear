using System;
using Gear.Utilities.UI.ImageExtensions;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gear.Utilities.UI.Widgets
{
    /// <summary>
    /// 环形滑杆：拖动轨道上的指针，按角度取值；填充用 <see cref="ImageEx"/> 的径向裁剪，
    /// 起点/方向由滑杆统一换算，避免和 shader 默认起点错位。
    /// </summary>
    [AddComponentMenu("UI/Gear/Radial Slider")]
    [DisallowMultipleComponent]
    public sealed class GearRadialSlider : MonoBehaviour,
        IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        [SerializeField] private RectTransform track;
        [SerializeField] private ImageEx fill;
        [SerializeField, Tooltip("可选把手；建议是 track 的子节点且锚点居中")] private RectTransform handle;
        [SerializeField] private float min;
        [SerializeField] private float max = 1f;
        [SerializeField] private float value = 0.5f;
        [SerializeField, Tooltip("0°=右，90°=上；默认从顶部开始")] private float startAngle = 90f;
        [SerializeField] private bool clockwise = true;
        [SerializeField, Min(0f)] private float step;
        [SerializeField, Range(0.1f, 1f)] private float handleRadiusFactor = 1f;
        [SerializeField] private UnityEvent<float> onValueChanged = new UnityEvent<float>();

        private bool dragging;

        public UnityEvent<float> OnValueChanged => onValueChanged;
        public event Action<float> ValueChanged;

        public float Min => min;
        public float Max => max;
        public float Value => value;
        public float Normalized => max - min <= 0.0001f ? 0f : Mathf.Clamp01((value - min) / (max - min));

        public float StartAngle
        {
            get => startAngle;
            set { startAngle = value; ApplyVisual(); }
        }

        public bool Clockwise
        {
            get => clockwise;
            set { clockwise = value; ApplyVisual(); }
        }

        public float Step
        {
            get => step;
            set { step = Mathf.Max(0f, value); SetValue(this.value, false); }
        }

        public RectTransform Track
        {
            get => track;
            set { track = value; ApplyVisual(); }
        }

        public ImageEx Fill
        {
            get => fill;
            set { fill = value; ApplyVisual(); }
        }

        public RectTransform Handle
        {
            get => handle;
            set { handle = value; ApplyVisual(); }
        }

        private void OnEnable()
        {
            ApplyVisual();
        }

        private void OnValidate()
        {
            max = Mathf.Max(min + 0.0001f, max);
            value = Mathf.Clamp(value, min, max);
            startAngle = Mathf.Repeat(startAngle, 360f);
        }

        /// <summary>运行时/测试绑定目标并立即应用。</summary>
        public void Configure(RectTransform trackRect, ImageEx fillImage, RectTransform handleRect = null)
        {
            track = trackRect;
            fill = fillImage;
            handle = handleRect;
            SetValue(value, false);
        }

        public void SetLimits(float newMin, float newMax)
        {
            min = newMin;
            max = Mathf.Max(newMin + 0.0001f, newMax);
            SetValue(value, false);
        }

        /// <summary>设置数值（带 step 量化）；越界自动夹取。</summary>
        public void SetValue(float newValue, bool notify = true)
        {
            float next = Mathf.Clamp(newValue, min, max);
            if (step > 0f)
            {
                float steps = Mathf.Round((next - min) / step);
                next = Mathf.Clamp(min + steps * step, min, max);
            }

            bool changed = !Mathf.Approximately(value, next);
            value = next;
            ApplyVisual();

            if (changed && notify)
            {
                onValueChanged?.Invoke(value);
                ValueChanged?.Invoke(value);
            }
        }

        public void SetNormalized(float normalized01, bool notify = true)
        {
            SetValue(Mathf.Lerp(min, max, Mathf.Clamp01(normalized01)), notify);
        }

        /// <summary>把 track 本地坐标点转成 0-1 并应用；测试和外部驱动用。</summary>
        public void ApplyPointer(Vector2 localPoint)
        {
            float angle = Mathf.Atan2(localPoint.y, localPoint.x) * Mathf.Rad2Deg;
            SetNormalized(NormalizedFromAngle(angle), true);
        }

        /// <summary>角度（度）→ 0-1；startAngle 处为 0，clockwise 时角度减小。</summary>
        public float NormalizedFromAngle(float angleDegrees)
        {
            float delta = Mathf.DeltaAngle(startAngle, angleDegrees);
            if (clockwise) delta = -delta;
            return Mathf.Repeat(delta, 360f) / 360f;
        }

        /// <summary>0-1 → 角度（度），用于把手/指针定位。</summary>
        public float AngleForNormalized(float normalized01)
        {
            float delta = normalized01 * 360f;
            if (clockwise) delta = -delta;
            return startAngle + delta;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            dragging = true;
            Drag(eventData);
        }

        public void OnBeginDrag(PointerEventData eventData) => dragging = true;

        public void OnDrag(PointerEventData eventData)
        {
            if (dragging) Drag(eventData);
        }

        public void OnEndDrag(PointerEventData eventData) => dragging = false;

        private void Drag(PointerEventData eventData)
        {
            RectTransform area = track != null ? track : (RectTransform)transform;
            if (area == null || area.rect.width <= 0.0001f) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    area, eventData.position, eventData.pressEventCamera, out Vector2 local))
            {
                return;
            }

            ApplyPointer(local);
        }

        /// <summary>应用填充裁剪与把手位置；不改布局尺寸。</summary>
        public void ApplyVisual()
        {
            float normalized = Normalized;

            if (fill != null)
            {
                fill.Clip = ImageEx.ClipMode.Radial;
                fill.ClipAmount = normalized;
                fill.ClipReverse = clockwise;
                // shader 的 radial t 从下方开始；把 startAngle 换算成同一套偏移。
                fill.ClipAngleOffset = Mathf.Repeat(startAngle + 90f, 360f);
            }

            if (handle == null) return;

            RectTransform area = track != null ? track : (RectTransform)transform;
            if (area == null) return;

            Rect rect = area.rect;
            float radius = Mathf.Min(rect.width, rect.height) * 0.5f * Mathf.Clamp01(handleRadiusFactor);
            float angle = AngleForNormalized(normalized);
            float rad = angle * Mathf.Deg2Rad;
            handle.anchoredPosition = rect.center + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * radius;
        }
    }
}
