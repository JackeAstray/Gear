using System;
using System.Collections.Generic;
using Gear.Utilities.UI.Styling;
using UnityEditor;
using UnityEngine;

namespace Gear.EditorTools.Styling
{
    /// <summary>
    /// Style Binder Inspector：基础字段用默认绘制，样式 ID 用下拉选择，并在末尾做 ID 校验。
    /// </summary>
    [CustomEditor(typeof(GearStyleBinder))]
    public sealed class GearStyleBinderEditor : UnityEditor.Editor
    {
        private static readonly string[] IdProperties =
        {
            "m_Script",
            "colorID", "fontID", "textStyleID", "spriteID", "gradientID", "shapeStyleID", "audioID",
            "disabledColorID", "normalColorID", "highlightedColorID", "pressedColorID", "selectedColorID",
        };

        private SerializedProperty colorID;
        private SerializedProperty fontID;
        private SerializedProperty textStyleID;
        private SerializedProperty spriteID;
        private SerializedProperty gradientID;
        private SerializedProperty shapeStyleID;
        private SerializedProperty audioID;
        private SerializedProperty disabledColorID;
        private SerializedProperty normalColorID;
        private SerializedProperty highlightedColorID;
        private SerializedProperty pressedColorID;
        private SerializedProperty selectedColorID;

        private void OnEnable()
        {
            colorID = serializedObject.FindProperty("colorID");
            fontID = serializedObject.FindProperty("fontID");
            textStyleID = serializedObject.FindProperty("textStyleID");
            spriteID = serializedObject.FindProperty("spriteID");
            gradientID = serializedObject.FindProperty("gradientID");
            shapeStyleID = serializedObject.FindProperty("shapeStyleID");
            audioID = serializedObject.FindProperty("audioID");
            disabledColorID = serializedObject.FindProperty("disabledColorID");
            normalColorID = serializedObject.FindProperty("normalColorID");
            highlightedColorID = serializedObject.FindProperty("highlightedColorID");
            pressedColorID = serializedObject.FindProperty("pressedColorID");
            selectedColorID = serializedObject.FindProperty("selectedColorID");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            GearStylePreset preset = ResolvePreset();

            DrawPropertiesExcluding(serializedObject, IdProperties);

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("样式 ID", EditorStyles.boldLabel);

            if (preset == null)
            {
                EditorGUILayout.HelpBox(
                    "当前没有样式预设：指定一个预设，或在 Resources/UITheme/GearStyleDefault 放一个默认预设。",
                    MessageType.Warning);
            }

            List<string> colors = ColorIds(preset);
            DrawIdField(colorID, "颜色", colors);
            DrawIdField(fontID, "字体", FontIds(preset));
            DrawIdField(textStyleID, "文字样式", TextStyleIds(preset));
            DrawIdField(spriteID, "精灵", SpriteIds(preset));
            DrawIdField(gradientID, "渐变", GradientIds(preset));
            DrawIdField(shapeStyleID, "形状样式", ShapeIds(preset));
            DrawIdField(audioID, "音效", AudioIds(preset));

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("五态颜色（留空回退主色）", EditorStyles.miniBoldLabel);
            DrawIdField(disabledColorID, "Disabled", colors);
            DrawIdField(normalColorID, "Normal", colors);
            DrawIdField(highlightedColorID, "Highlighted", colors);
            DrawIdField(pressedColorID, "Pressed", colors);
            DrawIdField(selectedColorID, "Selected", colors);

            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space(10f);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("应用当前样式", GUILayout.Height(22f))) ApplyToTarget(preset);
                if (GUILayout.Button("校验 ID", GUILayout.Height(22f), GUILayout.Width(80f))) Repaint();
            }

            DrawValidation(preset);
        }

        private GearStylePreset ResolvePreset()
        {
            SerializedProperty property = serializedObject.FindProperty("preset");
            GearStylePreset preset = property != null ? property.objectReferenceValue as GearStylePreset : null;
            return preset != null ? preset : GearStyleService.Current;
        }

        private void ApplyToTarget(GearStylePreset preset)
        {
            GearStyleBinder binder = target as GearStyleBinder;
            if (binder == null || preset == null) return;

            Undo.RecordObject(binder, "Apply Gear Style");
            binder.ApplyStyle(preset, 0f);
            EditorUtility.SetDirty(binder);
        }

        private void DrawIdField(SerializedProperty property, string label, List<string> ids)
        {
            if (property == null) return;

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(property, new GUIContent(label));

                if (ids.Count > 0 && GUILayout.Button("▾", EditorStyles.miniButton, GUILayout.Width(22f)))
                {
                    GenericMenu menu = new GenericMenu();
                    menu.AddItem(new GUIContent("(空)"), string.IsNullOrEmpty(property.stringValue),
                        () => ApplyId(property, string.Empty));

                    for (int i = 0; i < ids.Count; i++)
                    {
                        string captured = ids[i];
                        menu.AddItem(new GUIContent(captured), property.stringValue == captured,
                            () => ApplyId(property, captured));
                    }

                    menu.ShowAsContext();
                }
            }
        }

        private void ApplyId(SerializedProperty property, string value)
        {
            if (property == null) return;
            property.stringValue = value;
            serializedObject.ApplyModifiedProperties();
            Repaint();
        }

        private void DrawValidation(GearStylePreset preset)
        {
            if (preset == null) return;

            List<string> missing = new List<string>();
            Check(missing, "颜色", colorID, preset.HasColor);
            Check(missing, "字体", fontID, preset.HasFont);
            Check(missing, "文字样式", textStyleID, id => preset.TryGetTextStyle(id, out _));
            Check(missing, "精灵", spriteID, preset.HasSprite);
            Check(missing, "渐变", gradientID, preset.HasGradient);
            Check(missing, "形状样式", shapeStyleID, id => preset.TryGetShapeStyle(id, out _));
            Check(missing, "音效", audioID, id => preset.TryGetAudio(id, out _));
            Check(missing, "Disabled 颜色", disabledColorID, preset.HasColor);
            Check(missing, "Normal 颜色", normalColorID, preset.HasColor);
            Check(missing, "Highlighted 颜色", highlightedColorID, preset.HasColor);
            Check(missing, "Pressed 颜色", pressedColorID, preset.HasColor);
            Check(missing, "Selected 颜色", selectedColorID, preset.HasColor);

            if (missing.Count > 0)
            {
                EditorGUILayout.HelpBox(
                    "以下 ID 在预设中不存在，运行时会静默跳过：\n" + string.Join("、", missing),
                    MessageType.Warning);
            }
        }

        private static void Check(List<string> missing, string label, SerializedProperty property,
            Func<string, bool> exists)
        {
            if (property == null || string.IsNullOrEmpty(property.stringValue)) return;
            if (!exists(property.stringValue)) missing.Add(label + ":" + property.stringValue);
        }

        private static List<string> ColorIds(GearStylePreset preset) => Collect(preset?.Colors, item => item.id);
        private static List<string> FontIds(GearStylePreset preset) => Collect(preset?.Fonts, item => item.id);
        private static List<string> TextStyleIds(GearStylePreset preset) => Collect(preset?.TextStyles, item => item.id);
        private static List<string> SpriteIds(GearStylePreset preset) => Collect(preset?.Sprites, item => item.id);
        private static List<string> GradientIds(GearStylePreset preset) => Collect(preset?.Gradients, item => item.id);
        private static List<string> ShapeIds(GearStylePreset preset) => Collect(preset?.Shapes, item => item.id);
        private static List<string> AudioIds(GearStylePreset preset) => Collect(preset?.Audios, item => item.id);

        private static List<string> Collect<T>(IReadOnlyList<T> items, Func<T, string> getId) where T : class
        {
            List<string> ids = new List<string>();
            if (items == null) return ids;

            for (int i = 0; i < items.Count; i++)
            {
                string id = getId(items[i]);
                if (!string.IsNullOrEmpty(id) && !ids.Contains(id)) ids.Add(id);
            }

            return ids;
        }
    }
}
