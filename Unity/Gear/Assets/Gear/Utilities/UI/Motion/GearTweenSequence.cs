using System;
using System.Collections.Generic;
using DG.Tweening;
using Gear.Utilities.UI.ImageExtensions;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Gear.Utilities.UI.Motion
{
    /// <summary>动画目标类型；Inspector 只显示对应类型的引用。</summary>
    public enum GearTweenTargetType
    {
        RectTransform = 0,
        Graphic = 1,
        CanvasGroup = 2,
        ImageEx = 3,
    }

    /// <summary>一步动画改写的属性。</summary>
    public enum GearTweenProperty
    {
        MoveX = 0,
        MoveY = 1,
        MoveXY = 2,
        Scale = 3,
        RotationZ = 4,
        FadeGraphic = 5,
        FadeCanvasGroup = 6,
        ImageExClipAmount = 7,
        ImageExOutlineWidth = 8,
        ImageExBorderGlowIntensity = 9,
        GraphicColor = 10,
    }

    /// <summary>
    /// 序列中的一步：目标 + 属性 + 起止值 + 延迟/时长/缓动。
    /// 用显式引用而不是反射，避免运行时按字符串查找属性。
    /// </summary>
    [Serializable]
    public sealed class GearTweenStep
    {
        public string name = "Step";
        [Range(0, 3), Tooltip("时间线行号；同一轨道的步骤共用一行")] public int track;
        public GearTweenTargetType targetType = GearTweenTargetType.RectTransform;
        public GearTweenProperty property = GearTweenProperty.MoveX;

        public RectTransform rectTarget;
        public Graphic graphicTarget;
        public CanvasGroup canvasGroupTarget;
        public ImageEx imageExTarget;

        public bool useFrom;
        public float from;
        public float to;
        public Vector2 fromVector;
        public Vector2 toVector;
        public Color fromColor = Color.white;
        public Color toColor = Color.white;

        [Min(0f)] public float delay;
        [Min(0f)] public float duration = 0.25f;
        public Ease ease = Ease.OutQuad;
    }

    /// <summary>序列时间线上的一个回调事件（事件轨道）。</summary>
    [Serializable]
    public sealed class GearTweenEvent
    {
        public string name = "Event";
        [Min(0f)] public float time;
        public UnityEvent callback = new UnityEvent();
    }

    /// <summary>
    /// 可复用的动画序列资产：一组步骤 + 循环/倍速。运行时由 <see cref="GearTweenAnimator"/> 播放。
    /// 语义参考 Evo 的 Sequence，但步骤、目标与曲线都由 Gear 自己的数据模型持有。
    /// </summary>
    [CreateAssetMenu(menuName = "Gear/UI/Tween Sequence", fileName = "GearTweenSequence")]
    public sealed class GearTweenSequence : ScriptableObject
    {
        [SerializeField] private List<GearTweenStep> steps = new List<GearTweenStep>();
        [SerializeField] private List<GearTweenEvent> events = new List<GearTweenEvent>();
        [SerializeField] private bool loop;
        [SerializeField, Min(1)] private int loops = 1;
        [SerializeField, Min(0.01f)] private float timeScale = 1f;

        public IReadOnlyList<GearTweenStep> Steps => steps;
        public IReadOnlyList<GearTweenEvent> Events => events;
        public bool Loop => loop;
        public int Loops => loops;
        public float TimeScale => timeScale;

        /// <summary>所有步骤里最晚的结束时间（秒），不计循环。</summary>
        public float TotalDuration
        {
            get
            {
                float total = 0f;
                if (steps == null) return total;
                for (int i = 0; i < steps.Count; i++)
                {
                    GearTweenStep step = steps[i];
                    if (step == null) continue;
                    total = Mathf.Max(total, Mathf.Max(0f, step.delay) + Mathf.Max(0f, step.duration));
                }

                if (events != null)
                {
                    for (int i = 0; i < events.Count; i++)
                    {
                        GearTweenEvent evt = events[i];
                        if (evt != null) total = Mathf.Max(total, Mathf.Max(0f, evt.time));
                    }
                }

                return total;
            }
        }

        /// <summary>夹取负延迟/零时长/非法循环与倍速；编辑器和播放前都调用。</summary>
        public void Normalize()
        {
            if (steps == null) steps = new List<GearTweenStep>();
            if (events == null) events = new List<GearTweenEvent>();

            for (int i = 0; i < events.Count; i++)
            {
                GearTweenEvent evt = events[i];
                if (evt != null) evt.time = Mathf.Max(0f, evt.time);
            }

            for (int i = 0; i < steps.Count; i++)
            {
                GearTweenStep step = steps[i];
                if (step == null) continue;
                step.delay = Mathf.Max(0f, step.delay);
                step.duration = Mathf.Max(0.001f, step.duration);
            }

            loops = Mathf.Max(1, loops);
            timeScale = Mathf.Max(0.01f, timeScale);
        }

        private void OnValidate()
        {
            Normalize();
        }

#if UNITY_EDITOR
        public void EditorAddStep(GearTweenStep step)
        {
            if (step == null) return;
            steps.Add(step);
        }

        public void EditorClearSteps()
        {
            steps.Clear();
        }

        public void EditorAddEvent(GearTweenEvent evt)
        {
            if (evt == null) return;
            events.Add(evt);
        }

        public void EditorClearEvents()
        {
            events.Clear();
        }

        public void EditorSetLoops(int value)
        {
            loops = Mathf.Max(1, value);
        }

        public void EditorSetTimeScale(float value)
        {
            timeScale = Mathf.Max(0.01f, value);
        }
#endif
    }
}
