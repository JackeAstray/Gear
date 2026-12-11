using System.Collections.Generic;
using Gear.Utilities.UI.Motion;
using UnityEditor;
using UnityEngine;

namespace Gear.EditorTools.Motion
{
    /// <summary>
    /// 序列 Inspector：默认属性 + 一个只读的“迷你时间线”（延迟/时长条），方便在 Inspector 里看到节奏。
    /// 不是完整 Timeline：拖拽/多轨编辑留给后续 P4.2。
    /// </summary>
    [CustomEditor(typeof(GearTweenSequence))]
    public sealed class GearTweenSequenceEditor : UnityEditor.Editor
    {
        private SerializedProperty steps;
        private SerializedProperty events;
        private SerializedProperty loop;
        private SerializedProperty loops;
        private SerializedProperty timeScale;

        private readonly List<Rect> barRects = new List<Rect>();
        private readonly List<int> barIndices = new List<int>();
        private int dragIndex = -1;
        private bool dragResize;
        private float dragStartTime;
        private float dragStartDelay;
        private float dragStartDuration;
        private float dragTotal;
        private Rect dragArea;

        private void OnEnable()
        {
            steps = serializedObject.FindProperty("steps");
            events = serializedObject.FindProperty("events");
            loop = serializedObject.FindProperty("loop");
            loops = serializedObject.FindProperty("loops");
            timeScale = serializedObject.FindProperty("timeScale");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.PropertyField(loop, new GUIContent("循环"));
            EditorGUILayout.PropertyField(loops, new GUIContent("循环次数（0/负数 = 无限）"));
            EditorGUILayout.PropertyField(timeScale, new GUIContent("倍速"));
            EditorGUILayout.Space(6f);
            EditorGUILayout.PropertyField(steps, new GUIContent("步骤"), true);
            EditorGUILayout.Space(4f);
            EditorGUILayout.PropertyField(events, new GUIContent("事件（时间线回调）"), true);

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("添加步骤", GUILayout.Width(90f)))
                {
                    Undo.RecordObject(target, "Add Tween Step");
                    steps.arraySize++;
                    serializedObject.ApplyModifiedProperties();
                    EditorUtility.SetDirty(target);
                }

                if (GUILayout.Button("清空", GUILayout.Width(60f)))
                {
                    Undo.RecordObject(target, "Clear Tween Steps");
                    steps.arraySize = 0;
                    serializedObject.ApplyModifiedProperties();
                    EditorUtility.SetDirty(target);
                }

                if (GUILayout.Button("规范化", GUILayout.Width(70f)))
                {
                    ((GearTweenSequence)target).Normalize();
                    EditorUtility.SetDirty(target);
                }

                if (GUILayout.Button("添加事件", GUILayout.Width(76f)))
                {
                    Undo.RecordObject(target, "Add Tween Event");
                    events.arraySize++;
                    serializedObject.ApplyModifiedProperties();
                    EditorUtility.SetDirty(target);
                }

                if (GUILayout.Button("清空事件", GUILayout.Width(70f)))
                {
                    Undo.RecordObject(target, "Clear Tween Events");
                    events.arraySize = 0;
                    serializedObject.ApplyModifiedProperties();
                    EditorUtility.SetDirty(target);
                }
            }

            serializedObject.ApplyModifiedProperties();
            DrawTimeline();
        }

        private void DrawTimeline()
        {
            GearTweenSequence sequence = target as GearTweenSequence;
            if (sequence == null) return;

            float total = sequence.TotalDuration;
            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("时间线预览（4 轨；拖动条改延迟，拖右边缘改时长）", EditorStyles.boldLabel);

            Rect area = GUILayoutUtility.GetRect(0f, 72f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(area, new Color(0.16f, 0.16f, 0.16f, 1f));

            barRects.Clear();
            barIndices.Clear();

            if (total <= 0.0001f)
            {
                GUI.Label(area, "  空序列", EditorStyles.miniLabel);
                return;
            }

            IReadOnlyList<GearTweenStep> list = sequence.Steps;
            for (int i = 0; i < list.Count; i++)
            {
                GearTweenStep step = list[i];
                if (step == null) continue;

                float start = Mathf.Clamp01(step.delay / total);
                float width = Mathf.Clamp(step.duration / total, 0.002f, 1f - start);
                Rect bar = new Rect(
                    area.x + start * area.width,
                    area.y + 6f + Mathf.Clamp(step.track, 0, 3) * 15f,
                    Mathf.Max(3f, width * area.width),
                    12f);
                EditorGUI.DrawRect(bar, BarColor(step.property));
                GUI.Label(bar, string.IsNullOrEmpty(step.name) ? step.property.ToString() : step.name, EditorStyles.miniLabel);
                barRects.Add(bar);
                barIndices.Add(i);
            }

            for (int i = 0; i < sequence.Events.Count; i++)
            {
                GearTweenEvent evt = sequence.Events[i];
                if (evt == null) continue;

                float x = area.x + Mathf.Clamp01(evt.time / total) * area.width;
                EditorGUI.DrawRect(new Rect(x - 1f, area.y + 2f, 2f, area.height - 4f),
                    new Color(0.95f, 0.85f, 0.25f, 0.9f));
                GUI.Label(new Rect(x + 3f, area.y + area.height - 16f, 90f, 14f),
                    string.IsNullOrEmpty(evt.name) ? "Event" : evt.name, EditorStyles.miniLabel);
            }

            HandleTimelineEvents(area, total);
        }

        private void HandleTimelineEvents(Rect area, float total)
        {
            Event current = Event.current;
            if (current == null) return;

            if (current.type == EventType.MouseDown && current.button == 0 && dragIndex < 0)
            {
                for (int i = 0; i < barRects.Count; i++)
                {
                    if (!barRects[i].Contains(current.mousePosition)) continue;

                    dragIndex = barIndices[i];
                    dragResize = current.mousePosition.x >= barRects[i].xMax - 6f;
                    dragArea = area;
                    dragTotal = total;
                    dragStartTime = TimeAt(current.mousePosition.x, area, total);
                    SerializedProperty element = steps.GetArrayElementAtIndex(dragIndex);
                    dragStartDelay = element.FindPropertyRelative("delay").floatValue;
                    dragStartDuration = element.FindPropertyRelative("duration").floatValue;
                    Undo.RecordObject(target, "Edit Tween Timing");
                    current.Use();
                    return;
                }
            }

            if (current.type == EventType.MouseDrag && dragIndex >= 0)
            {
                float delta = TimeAt(current.mousePosition.x, dragArea, dragTotal) - dragStartTime;
                SerializedProperty element = steps.GetArrayElementAtIndex(dragIndex);
                if (dragResize)
                    element.FindPropertyRelative("duration").floatValue = Mathf.Max(0.001f, dragStartDuration + delta);
                else
                    element.FindPropertyRelative("delay").floatValue = Mathf.Max(0f, dragStartDelay + delta);

                serializedObject.ApplyModifiedProperties();
                EditorUtility.SetDirty(target);
                current.Use();
                Repaint();
                return;
            }

            if (current.type == EventType.MouseUp && dragIndex >= 0)
            {
                dragIndex = -1;
                current.Use();
            }
        }

        private static float TimeAt(float mouseX, Rect area, float total)
        {
            if (area.width <= 0.0001f) return 0f;
            return Mathf.Clamp01((mouseX - area.x) / area.width) * total;
        }

        private static Color BarColor(GearTweenProperty property)
        {
            switch (property)
            {
                case GearTweenProperty.MoveX:
                case GearTweenProperty.MoveY:
                case GearTweenProperty.MoveXY: return new Color(0.28f, 0.55f, 0.95f, 0.85f);
                case GearTweenProperty.Scale:
                case GearTweenProperty.RotationZ: return new Color(0.95f, 0.65f, 0.25f, 0.85f);
                case GearTweenProperty.FadeGraphic:
                case GearTweenProperty.FadeCanvasGroup:
                case GearTweenProperty.GraphicColor: return new Color(0.55f, 0.8f, 0.4f, 0.85f);
                default: return new Color(0.75f, 0.4f, 0.85f, 0.85f);
            }
        }
    }
}
