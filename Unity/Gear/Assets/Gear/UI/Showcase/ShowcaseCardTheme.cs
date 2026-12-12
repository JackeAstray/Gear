using System.Collections.Generic;
using Gear.Utilities.UI.ImageExtensions;
using Gear.Utilities.UI.Interaction;
using Gear.Utilities.UI.Navigation;
using Gear.Utilities.UI.Widgets;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gear.UI.Showcase
{
    /// <summary>展示卡里的控件 chrome 跟随主题；shape/material/effects 预览保持原色。</summary>
    internal static class ShowcaseCardTheme
    {
        private static readonly HashSet<string> ControlPages = new HashSet<string>
        {
            "widgets", "data", "motion", "overlays", "text",
        };

        internal static bool IsControlPage(string pageId) =>
            !string.IsNullOrEmpty(pageId) && ControlPages.Contains(pageId);

        internal static void Apply(GameObject root, ImageExThemeAsset theme)
        {
            if (root == null || theme == null) return;

            Color surface = theme.TryGetColor("SurfaceRaised", out Color s) ? s : new Color(0.9f, 0.918f, 0.95f, 1f);
            Color accent = theme.TryGetColor("Accent", out Color a) ? a : new Color(0.23f, 0.43f, 1f, 1f);
            Color selected = Color.Lerp(accent, Color.white, 0.65f);

            TMP_Text[] texts = root.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text text = texts[i];
                if (text == null || text.GetComponent<GearThemeColorTarget>() != null) continue;
                // 日历自己按日期状态控制文字色（今天/选中/补位），不要再被通用 Text 覆盖。
                if (text.GetComponentInParent<GearCalendar>() != null) continue;

                // Tab / Stepper / PageView 的标签颜色由控件自己维护（选中/未选/页面内容）。
                if (text.GetComponentInParent<GearTabGroup>() != null ||
                    text.GetComponentInParent<GearStepper>() != null ||
                    text.GetComponentInParent<GearPageView>() != null) continue;

                if (HasSaturatedAncestor(text.transform)) continue;
                Bind(text, "Text");
            }

            GearInteractiveTint[] tints = root.GetComponentsInChildren<GearInteractiveTint>(true);
            for (int i = 0; i < tints.Length; i++)
            {
                GearInteractiveTint tint = tints[i];
                if (tint == null) continue;

                // 日历自己管理 Header/日期按钮的白色与选中色，不能被改成 SurfaceRaised。
                if (tint.GetComponentInParent<GearCalendar>() != null) continue;

                // 只重染原本就是深色底的按钮；白色图标、彩色按钮保持原设计。
                Graphic tintTarget = tint.Target;
                if (tintTarget == null || !IsDarkNeutral(tintTarget.color)) continue;

                tint.SetColors(surface,
                    Color.Lerp(surface, Color.white, 0.12f),
                    Color.Lerp(surface, Color.black, 0.18f),
                    selected,
                    new Color(surface.r, surface.g, surface.b, 0.45f));
            }

            ImageEx[] images = root.GetComponentsInChildren<ImageEx>(true);
            for (int i = 0; i < images.Length; i++)
            {
                ImageEx image = images[i];
                if (image == null || image.GetComponent<GearInteractiveTint>() != null) continue;

                // 纯 hover 预览的底色经常是透明的，鼠标移出后只剩空气；
                // 给控制类卡片补一层基础 Surface，让悬停前后都有可见框。
                if (image.color.a < 0.5f && HasHoverEffect(image))
                {
                    image.color = surface;
                    if (image.GetComponent<GearThemeColorTarget>() == null) Bind(image, "Surface");
                    continue;
                }

                if (HasEffect(image) || !IsDarkNeutral(image.color)) continue;

                if (image.GetComponent<GearThemeColorTarget>() != null)
                {
                    // 有些卡片的根 target 指向子 Graphic，根背景仍是深色；这里补写底色。
                    image.color = surface;
                    continue;
                }

                Bind(image, "SurfaceRaised");
            }
        }

        private static void Bind(Graphic graphic, string token)
        {
            if (graphic == null) return;
            GearThemeColorTarget target = graphic.GetComponent<GearThemeColorTarget>();
            if (target == null) target = graphic.gameObject.AddComponent<GearThemeColorTarget>();
            target.Configure(token, graphic);
        }

        private static bool HasHoverEffect(ImageEx image)
        {
            return image.GetComponent<ImageExPointerGlow>() != null ||
                   image.GetComponent<ImageExSpotlight>() != null;
        }

        private static bool HasEffect(Component component)
        {
            MonoBehaviour[] behaviours = component.GetComponents<MonoBehaviour>();
            for (int i = 0; i < behaviours.Length; i++)
            {
                string typeName = behaviours[i].GetType().Name;
                if (typeName.Contains("Effect") || typeName.Contains("Pattern") ||
                    typeName.Contains("Curtain") || typeName.Contains("Topographic") ||
                    typeName.Contains("Ink"))
                    return true;
            }

            return false;
        }

        private static bool HasSaturatedAncestor(Transform transform)
        {
            Transform current = transform != null ? transform.parent : null;
            for (int depth = 0; depth < 4 && current != null; depth++, current = current.parent)
            {
                Graphic graphic = current.GetComponent<Graphic>();
                if (graphic == null || graphic.color.a < 0.5f) continue;

                Color color = graphic.color;
                float max = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
                float min = Mathf.Min(color.r, Mathf.Min(color.g, color.b));
                if (max - min > 0.12f && max < 0.85f) return true;
            }

            return false;
        }

        private static bool IsDarkNeutral(Color color)
        {
            if (color.a < 0.5f) return false;
            float max = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
            float min = Mathf.Min(color.r, Mathf.Min(color.g, color.b));
            float luminance = 0.2126f * color.r + 0.7152f * color.g + 0.0722f * color.b;
            return luminance < 0.25f && max - min < 0.08f;
        }
    }

    /// <summary>挂在控制类展示卡上，主题切换时重刷卡片 chrome。</summary>
    [DisallowMultipleComponent]
    public sealed class ShowcaseThemeTarget : MonoBehaviour, IGearThemeTarget
    {
        private string pageId;

        public void Configure(string id)
        {
            pageId = id;
            if (ShowcaseCardTheme.IsControlPage(pageId))
                ShowcaseCardTheme.Apply(gameObject, GearThemeRegistry.Current);
        }

        private void OnEnable()
        {
            GearThemeRegistry.Register(this);
            if (ShowcaseCardTheme.IsControlPage(pageId))
                ShowcaseCardTheme.Apply(gameObject, GearThemeRegistry.Current);
        }

        private void OnDisable() => GearThemeRegistry.Unregister(this);

        public void ApplyTheme(ImageExThemeAsset theme, float transitionSeconds)
        {
            if (ShowcaseCardTheme.IsControlPage(pageId))
                ShowcaseCardTheme.Apply(gameObject, theme);
        }
    }
}
