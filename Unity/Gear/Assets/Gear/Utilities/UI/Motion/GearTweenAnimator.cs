using System;
using DG.Tweening;
using DG.Tweening.Core;
using Gear.Utilities.UI.ImageExtensions;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Gear.Utilities.UI.Motion
{
    /// <summary>
    /// 播放 <see cref="GearTweenSequence"/> 的运行时组件：按 delay 插入 DOTween Sequence，
    /// 支持循环、倍速、非 scaled 时间与完成事件。只读取序列资产，不修改它。
    /// </summary>
    [AddComponentMenu("UI/Gear/Tween Animator")]
    [DisallowMultipleComponent]
    public sealed class GearTweenAnimator : MonoBehaviour
    {
        [SerializeField] private GearTweenSequence sequence;
        [SerializeField] private bool playOnEnable = true;
        [SerializeField] private bool stopOnDisable = true;
        [SerializeField] private bool useUnscaledTime = true;
        [SerializeField] private UnityEvent onComplete = new UnityEvent();

        private Sequence active;

        public GearTweenSequence Sequence
        {
            get => sequence;
            set => sequence = value;
        }

        public bool IsPlaying => active != null && active.IsActive();

        private void OnEnable()
        {
            if (playOnEnable) Play();
        }

        private void OnDisable()
        {
            if (stopOnDisable) Stop(false);
        }

        private void OnDestroy()
        {
            Stop(false);
        }

        /// <summary>从头播放；已有序列会先被终止。</summary>
        public void Play()
        {
            Stop(false);
            if (sequence == null) return;

            Sequence seq = DOTween.Sequence();
            seq.SetUpdate(useUnscaledTime);
            seq.SetAutoKill(true);

            int count = 0;
            for (int i = 0; i < sequence.Steps.Count; i++)
            {
                GearTweenStep step = sequence.Steps[i];
                if (step == null) continue;

                Tween tween = CreateTween(step);
                if (tween == null) continue;

                seq.Insert(Mathf.Max(0f, step.delay), tween);
                count++;
            }

            int callbackCount = 0;
            for (int i = 0; i < sequence.Events.Count; i++)
            {
                GearTweenEvent evt = sequence.Events[i];
                if (evt == null) continue;

                seq.InsertCallback(Mathf.Max(0f, evt.time), () => evt.callback?.Invoke());
                callbackCount++;
            }

            if (count == 0 && callbackCount == 0)
            {
                seq.Kill();
                HandleComplete();
                return;
            }

            // 事件轨道可能比所有 tween 更晚；用一条空 tween 把序列时长撑到 TotalDuration。
            float total = Mathf.Max(0.001f, sequence.TotalDuration);
            seq.Insert(0f, DOTween.To(EmptyFloat, EmptySetter, 0f, total));

            if (sequence.Loop)
            {
                int loops = sequence.Loops <= 0 ? -1 : sequence.Loops;
                if (loops != 1) seq.SetLoops(loops, LoopType.Restart);
            }

            seq.timeScale = Mathf.Max(0.01f, sequence.TimeScale);
            seq.OnComplete(HandleComplete);
            active = seq;
            seq.Play();
        }

        /// <summary>终止当前序列；complete=true 时跳到末帧。</summary>
        public void Stop(bool complete = false)
        {
            if (active == null) return;

            Sequence current = active;
            active = null;
            current.Kill(complete);
        }

        private void HandleComplete()
        {
            active = null;
            onComplete?.Invoke();
        }

        private Tween CreateTween(GearTweenStep step)
        {
            switch (step.property)
            {
                case GearTweenProperty.MoveX:
                {
                    RectTransform target = step.rectTarget;
                    if (target == null) return null;
                    return FloatTween(
                        () => target.anchoredPosition.x,
                        value =>
                        {
                            Vector2 position = target.anchoredPosition;
                            position.x = value;
                            target.anchoredPosition = position;
                        },
                        step);
                }
                case GearTweenProperty.MoveY:
                {
                    RectTransform target = step.rectTarget;
                    if (target == null) return null;
                    return FloatTween(
                        () => target.anchoredPosition.y,
                        value =>
                        {
                            Vector2 position = target.anchoredPosition;
                            position.y = value;
                            target.anchoredPosition = position;
                        },
                        step);
                }
                case GearTweenProperty.MoveXY:
                {
                    RectTransform target = step.rectTarget;
                    if (target == null) return null;
                    if (step.useFrom) target.anchoredPosition = step.fromVector;
                    return DOTween.To(() => target.anchoredPosition, value => target.anchoredPosition = value,
                        step.toVector, Mathf.Max(0.001f, step.duration)).SetEase(step.ease);
                }
                case GearTweenProperty.Scale:
                {
                    RectTransform target = step.rectTarget;
                    if (target == null) return null;
                    if (step.useFrom) target.localScale = Vector3.one * step.from;
                    return DOTween.To(() => target.localScale.x,
                        value => target.localScale = new Vector3(value, value, value),
                        step.to, Mathf.Max(0.001f, step.duration)).SetEase(step.ease);
                }
                case GearTweenProperty.RotationZ:
                {
                    RectTransform target = step.rectTarget;
                    if (target == null) return null;
                    return FloatTween(
                        () => target.localEulerAngles.z,
                        value =>
                        {
                            Vector3 euler = target.localEulerAngles;
                            euler.z = value;
                            target.localEulerAngles = euler;
                        },
                        step);
                }
                case GearTweenProperty.FadeGraphic:
                {
                    Graphic target = step.graphicTarget;
                    if (target == null) return null;
                    if (step.useFrom)
                    {
                        Color color = target.color;
                        color.a = step.from;
                        target.color = color;
                    }

                    return DOTween.ToAlpha(() => target.color, value => target.color = value,
                        step.to, Mathf.Max(0.001f, step.duration)).SetEase(step.ease);
                }
                case GearTweenProperty.FadeCanvasGroup:
                {
                    CanvasGroup target = step.canvasGroupTarget;
                    if (target == null) return null;
                    return FloatTween(() => target.alpha, value => target.alpha = value, step);
                }
                case GearTweenProperty.ImageExClipAmount:
                {
                    ImageEx target = step.imageExTarget;
                    if (target == null) return null;
                    return FloatTween(() => target.ClipAmount, value => target.ClipAmount = value, step);
                }
                case GearTweenProperty.ImageExOutlineWidth:
                {
                    ImageEx target = step.imageExTarget;
                    if (target == null) return null;
                    return FloatTween(() => target.OutlineWidth, value => target.OutlineWidth = value, step);
                }
                case GearTweenProperty.ImageExBorderGlowIntensity:
                {
                    ImageEx target = step.imageExTarget;
                    if (target == null) return null;
                    return FloatTween(() => target.BorderGlowIntensity, value => target.BorderGlowIntensity = value, step);
                }
                case GearTweenProperty.GraphicColor:
                {
                    Graphic target = step.graphicTarget;
                    if (target == null) return null;
                    if (step.useFrom) target.color = step.fromColor;
                    return DOTween.To(() => target.color, value => target.color = value, step.toColor,
                        Mathf.Max(0.001f, step.duration)).SetEase(step.ease);
                }
                default:
                    return null;
            }
        }

        private static Tween FloatTween(DOGetter<float> getter, DOSetter<float> setter, GearTweenStep step)
        {
            if (step.useFrom) setter(step.from);
            return DOTween.To(getter, setter, step.to, Mathf.Max(0.001f, step.duration)).SetEase(step.ease);
        }

        private static float EmptyFloat() => 0f;
        private static void EmptySetter(float value) { }
    }
}
