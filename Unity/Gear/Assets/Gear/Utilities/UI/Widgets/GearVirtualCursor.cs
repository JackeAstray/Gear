using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Gear.Utilities.UI.Widgets
{
    /// <summary>
    /// 虚拟光标：手柄右摇杆/十字键驱动一个 UI 指针，按 South 键点击当前悬停目标。
    /// 与 UGUI EventSystem/GraphicRaycaster 共用射线；只负责指针移动、悬停与点击派发，
    /// 不接管 UIInputSystem 的焦点导航——两者同时开启会争用方向输入，业务层需二选一。
    /// </summary>
    [AddComponentMenu("UI/Gear/Virtual Cursor")]
    [DisallowMultipleComponent]
    public sealed class GearVirtualCursor : MonoBehaviour
    {
        [SerializeField, Tooltip("指针视觉；为空时使用自身 RectTransform")] private RectTransform cursor;
        [SerializeField] private Canvas canvas;
        [SerializeField] private GraphicRaycaster raycaster;
        [SerializeField, Min(0f)] private float moveSpeed = 900f;
        [SerializeField, Range(0f, 1f)] private float deadZone = 0.2f;
        [SerializeField] private bool enableInput = true;
        [SerializeField] private bool submitOnGamepadSouth = true;

        private PointerEventData pointerData;
        private GameObject hovered;
        private bool pointerDirty = true;

        public RectTransform Cursor => cursor != null ? cursor : (RectTransform)transform;
        public bool EnableInput
        {
            get => enableInput;
            set => enableInput = value;
        }

        public GameObject Hovered => hovered;
        public float MoveSpeed => moveSpeed;
        public float DeadZone => deadZone;

        private void OnEnable()
        {
            if (canvas == null) canvas = GetComponentInParent<Canvas>();
            if (raycaster == null) raycaster = GetComponentInParent<GraphicRaycaster>();
            pointerData = new PointerEventData(EventSystem.current);
            pointerDirty = true;
        }

        private void OnDisable()
        {
            SetHovered(null);
        }

        /// <summary>运行时/测试配置。</summary>
        public void Configure(RectTransform cursorRect, Canvas targetCanvas, GraphicRaycaster targetRaycaster)
        {
            cursor = cursorRect;
            canvas = targetCanvas;
            raycaster = targetRaycaster;
            pointerDirty = true;
        }

        private void Update()
        {
            if (!enableInput) return;

            RectTransform target = Cursor;
            if (target == null) return;

            Gamepad pad = Gamepad.current;
            Vector2 stick = pad != null ? pad.rightStick.ReadValue() : Vector2.zero;
            if (pad != null && stick.sqrMagnitude <= deadZone * deadZone)
                stick = pad.dpad.ReadValue();

            Vector2 next = ApplyStick(target.anchoredPosition, stick, moveSpeed, Time.unscaledDeltaTime,
                GetBounds(target), deadZone);
            if (next != target.anchoredPosition)
            {
                target.anchoredPosition = next;
                pointerDirty = true;
            }

            if (pointerDirty)
            {
                UpdatePointer();
                pointerDirty = false;
            }

            if (submitOnGamepadSouth && pad != null && pad.buttonSouth.wasPressedThisFrame)
                Submit();
        }

        /// <summary>把指针移动到指定 position，并刷新悬停/点击目标（测试与外部驱动用）。</summary>
        public void SetPosition(Vector2 anchoredPosition)
        {
            RectTransform target = Cursor;
            if (target == null) return;
            target.anchoredPosition = anchoredPosition;
            pointerDirty = true;
            UpdatePointer();
        }

        /// <summary>点击当前悬停目标；没有目标时静默跳过。</summary>
        public void Submit()
        {
            if (hovered == null) return;

            PointerEventData data = BuildPointerData();
            ExecuteEvents.Execute(hovered, data, ExecuteEvents.pointerClickHandler);
            ExecuteEvents.Execute(hovered, data, ExecuteEvents.submitHandler);
        }

        private void UpdatePointer()
        {
            EventSystem system = EventSystem.current;
            if (system == null || raycaster == null)
            {
                SetHovered(null);
                return;
            }

            pointerData.position = ScreenPosition();

            List<RaycastResult> results = new List<RaycastResult>();
            system.RaycastAll(pointerData, results);

            GameObject target = null;
            for (int i = 0; i < results.Count; i++)
            {
                if (results[i].gameObject != null)
                {
                    target = results[i].gameObject;
                    break;
                }
            }

            SetHovered(target);
        }

        private void SetHovered(GameObject target)
        {
            if (hovered == target) return;
            PointerEventData data = BuildPointerData();

            if (hovered != null)
                ExecuteEvents.Execute(hovered, data, ExecuteEvents.pointerExitHandler);

            hovered = target;

            if (hovered != null)
                ExecuteEvents.Execute(hovered, data, ExecuteEvents.pointerEnterHandler);
        }

        private PointerEventData BuildPointerData()
        {
            if (pointerData == null) pointerData = new PointerEventData(EventSystem.current);
            pointerData.position = ScreenPosition();
            pointerData.button = PointerEventData.InputButton.Left;
            pointerData.clickCount = 1;
            return pointerData;
        }

        private Vector2 ScreenPosition()
        {
            RectTransform target = Cursor;
            if (target == null) return Vector2.zero;
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                return RectTransformUtility.WorldToScreenPoint(EventCamera(), target.position);
            return target.position;
        }

        private Camera EventCamera()
        {
            if (canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay) return null;
            return canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
        }

        private Rect GetBounds(RectTransform target)
        {
            RectTransform root = canvas != null ? (RectTransform)canvas.transform : target.parent as RectTransform;
            return root != null ? root.rect : new Rect(-1000f, -1000f, 2000f, 2000f);
        }

        /// <summary>摇杆向量 → 新位置：死区内不动，越界夹到 rect；纯函数。</summary>
        public static Vector2 ApplyStick(Vector2 current, Vector2 stick, float speed, float deltaTime, Rect bounds,
            float deadZone = 0.2f)
        {
            if (stick.sqrMagnitude <= 0.0001f || speed <= 0f || deltaTime <= 0f) return current;
            if (deadZone >= 1f) return current;

            float magnitude = Mathf.Clamp01((stick.magnitude - deadZone) / Mathf.Max(0.0001f, 1f - deadZone));
            if (magnitude <= 0f) return current;

            Vector2 next = current + stick.normalized * (speed * magnitude * deltaTime);
            return ClampToRect(next, bounds);
        }

        /// <summary>把点夹在 rect 内；rect 无尺寸时原样返回。</summary>
        public static Vector2 ClampToRect(Vector2 position, Rect rect)
        {
            if (rect.width <= 0.0001f || rect.height <= 0.0001f) return position;
            return new Vector2(
                Mathf.Clamp(position.x, rect.xMin, rect.xMax),
                Mathf.Clamp(position.y, rect.yMin, rect.yMax));
        }
    }
}
