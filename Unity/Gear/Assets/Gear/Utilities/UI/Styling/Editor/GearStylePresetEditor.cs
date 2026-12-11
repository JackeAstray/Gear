using System.Collections.Generic;
using Gear.Utilities.UI.Styling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Gear.EditorTools.Styling
{
    /// <summary>
    /// 样式预设 Inspector：画七类条目、重复 ID 警告、应用到场景。
    /// 条目本身由 GearStylePreset 的序列化字段持有，编辑器只负责增删与提示。
    /// </summary>
    [CustomEditor(typeof(GearStylePreset))]
    public sealed class GearStylePresetEditor : UnityEditor.Editor
    {
        private SerializedProperty theme;
        private SerializedProperty colors;
        private SerializedProperty fonts;
        private SerializedProperty textStyles;
        private SerializedProperty sprites;
        private SerializedProperty gradients;
        private SerializedProperty shapes;
        private SerializedProperty audios;

        private void OnEnable()
        {
            theme = serializedObject.FindProperty("theme");
            colors = serializedObject.FindProperty("colors");
            fonts = serializedObject.FindProperty("fonts");
            textStyles = serializedObject.FindProperty("textStyles");
            sprites = serializedObject.FindProperty("sprites");
            gradients = serializedObject.FindProperty("gradients");
            shapes = serializedObject.FindProperty("shapes");
            audios = serializedObject.FindProperty("audios");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.HelpBox(
                "样式 ID 是组件与预设之间的唯一契约：改 ID 要同步改绑定器，或在绑定器 Inspector 里重新选。",
                MessageType.Info);

            if (theme != null)
                EditorGUILayout.PropertyField(theme, new GUIContent("旧主题（可选）", "颜色/字体/精灵/渐变在自身 ID 不存在时回退到这里"));

            DrawList(colors, "颜色样式", "颜色");
            DrawList(fonts, "字体", "字体");
            DrawList(textStyles, "文字样式", "文字样式");
            DrawList(sprites, "精灵", "精灵");
            DrawList(gradients, "渐变", "渐变");
            DrawList(shapes, "形状样式", "形状样式");
            DrawList(audios, "音效", "音效");

            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space(10f);
            if (GUILayout.Button("应用当前预设到场景中的所有 Style Binder", GUILayout.Height(24f)))
                ApplyToScene();
        }

        private void DrawList(SerializedProperty list, string title, string itemName)
        {
            if (list == null) return;

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(list, true);

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("添加" + itemName, GUILayout.Width(110f)))
                {
                    list.arraySize++;
                    serializedObject.ApplyModifiedProperties();
                    EditorUtility.SetDirty(target);
                }
            }

            WarnDuplicateIds(list, title);
        }

        private static void WarnDuplicateIds(SerializedProperty list, string label)
        {
            HashSet<string> ids = new HashSet<string>();
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                SerializedProperty id = element?.FindPropertyRelative("id");
                if (id == null || string.IsNullOrEmpty(id.stringValue)) continue;

                if (!ids.Add(id.stringValue))
                {
                    EditorGUILayout.HelpBox(
                        label + " 中存在重复 ID「" + id.stringValue + "」，运行时只会取第一条。",
                        MessageType.Warning);
                }
            }
        }

        private void ApplyToScene()
        {
            GearStylePreset preset = target as GearStylePreset;
            if (preset == null) return;

            GearStyleBinder[] binders = UnityEngine.Object.FindObjectsByType<GearStyleBinder>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            for (int i = 0; i < binders.Length; i++)
            {
                Undo.RecordObject(binders[i], "Apply Gear Style");
                binders[i].ApplyStyle(preset, 0f);
                EditorUtility.SetDirty(binders[i]);
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[GearStyle] 已应用预设「" + preset.name + "」到 " + binders.Length + " 个 Style Binder。");
        }
    }
}
