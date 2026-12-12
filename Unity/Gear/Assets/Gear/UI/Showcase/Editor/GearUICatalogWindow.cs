using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Gear.UI.Showcase.Editor
{
    /// <summary>
    /// 控件目录：扫描指定目录下的 UI 预制体，按子目录分类，支持搜索、预览、实例化到场景。
    /// 语义参考 Evo 的 UI Catalog，但只浏览工程里已有的 Gear 预制体，不内置第三方模板。
    /// </summary>
    public sealed class GearUICatalogWindow : EditorWindow
    {
        private const string DefaultRoot = "Assets/Gear/UI";

        private sealed class Entry
        {
            public string Path;
            public string Name;
            public string Category;
            public GameObject Prefab;
            public Texture2D Preview;
        }

        private readonly List<Entry> entries = new List<Entry>();
        private string search = string.Empty;
        private string root = DefaultRoot;
        private Vector2 scroll;
        private bool parentToSelection = true;

        [MenuItem("Gear/界面/控件目录", false, 24)]
        private static void Open()
        {
            GearUICatalogWindow window = GetWindow<GearUICatalogWindow>();
            window.titleContent = new GUIContent("Gear 控件目录");
            window.minSize = new Vector2(560f, 420f);
            window.Show();
        }

        private void OnEnable()
        {
            Refresh();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                search = EditorGUILayout.TextField("搜索", search, GUILayout.MinWidth(140f));
                if (GUILayout.Button("刷新", GUILayout.Width(56f))) Refresh();
                if (GUILayout.Button("选择根目录", GUILayout.Width(86f))) PickRoot();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                root = EditorGUILayout.TextField("根目录", root);
                parentToSelection = EditorGUILayout.ToggleLeft("挂到当前选中", parentToSelection,
                    GUILayout.Width(110f));
            }

            EditorGUILayout.HelpBox(
                "扫描 " + root + " 下的 Prefab；分类取根目录后的第一级子目录。实例化走 PrefabUtility，可 Undo。",
                MessageType.Info);

            List<Entry> filtered = Filter();
            GUILayout.Label("共 " + entries.Count + " 个 · 显示 " + filtered.Count, EditorStyles.miniLabel);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            string lastCategory = null;
            for (int i = 0; i < filtered.Count; i++)
            {
                Entry entry = filtered[i];
                if (entry.Category != lastCategory)
                {
                    lastCategory = entry.Category;
                    EditorGUILayout.Space(8f);
                    EditorGUILayout.LabelField(lastCategory, EditorStyles.boldLabel);
                }

                DrawEntry(entry);
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawEntry(Entry entry)
        {
            using (new EditorGUILayout.VerticalScope("box"))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    Rect previewRect = GUILayoutUtility.GetRect(56f, 56f, GUILayout.Width(56f),
                        GUILayout.Height(56f));
                    if (entry.Preview == null)
                        entry.Preview = AssetPreview.GetAssetPreview(entry.Prefab);
                    if (entry.Preview != null)
                        GUI.DrawTexture(previewRect, entry.Preview, ScaleMode.ScaleToFit, true);
                    else
                        EditorGUI.DrawRect(previewRect, new Color(0.18f, 0.18f, 0.18f, 1f));

                    using (new EditorGUILayout.VerticalScope())
                    {
                        EditorGUILayout.LabelField(entry.Name, EditorStyles.boldLabel);
                        EditorGUILayout.LabelField(entry.Path, EditorStyles.miniLabel);
                    }

                    if (GUILayout.Button("选中", GUILayout.Width(48f))) Ping(entry.Prefab);
                    if (GUILayout.Button("打开", GUILayout.Width(48f))) AssetDatabase.OpenAsset(entry.Prefab);
                    if (GUILayout.Button("实例化", GUILayout.Width(62f))) Instantiate(entry.Prefab);
                }
            }
        }

        private void Refresh()
        {
            entries.Clear();
            if (!AssetDatabase.IsValidFolder(root))
            {
                Debug.LogWarning("[GearUICatalog] 目录不存在：" + root);
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { root });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;

                string relative = path.StartsWith(root + "/") ? path.Substring(root.Length + 1) : path;
                string directory = Path.GetDirectoryName(relative);
                string category = string.IsNullOrEmpty(directory) ? "未分类" : directory.Replace('\\', '/');
                if (category.Contains("/")) category = category.Substring(0, category.IndexOf('/'));

                entries.Add(new Entry
                {
                    Path = path,
                    Name = Path.GetFileNameWithoutExtension(path),
                    Category = category,
                    Prefab = prefab,
                });
            }

            entries.Sort((a, b) =>
            {
                int categoryCompare = string.CompareOrdinal(a.Category, b.Category);
                return categoryCompare != 0 ? categoryCompare : string.CompareOrdinal(a.Name, b.Name);
            });

            Repaint();
        }

        private List<Entry> Filter()
        {
            if (string.IsNullOrEmpty(search)) return entries;

            string query = search.Trim().ToLowerInvariant();
            List<Entry> result = new List<Entry>();
            for (int i = 0; i < entries.Count; i++)
            {
                Entry entry = entries[i];
                if (entry.Name.ToLowerInvariant().Contains(query)
                    || entry.Path.ToLowerInvariant().Contains(query)
                    || entry.Category.ToLowerInvariant().Contains(query))
                {
                    result.Add(entry);
                }
            }

            return result;
        }

        private void Instantiate(GameObject prefab)
        {
            if (prefab == null) return;

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(instance, "Create UI Element");

            if (parentToSelection && Selection.activeTransform != null
                && Selection.activeTransform is RectTransform parentRect)
            {
                instance.transform.SetParent(parentRect, false);
            }

            Selection.activeGameObject = instance;
            EditorSceneManager.MarkSceneDirty(instance.scene);
        }

        private static void Ping(Object target)
        {
            Selection.activeObject = target;
            EditorGUIUtility.PingObject(target);
        }

        private void PickRoot()
        {
            string absolute = EditorUtility.OpenFolderPanel("选择控件根目录", string.Empty, string.Empty);
            if (string.IsNullOrEmpty(absolute)) return;

            string relative = FileUtil.GetProjectRelativePath(absolute);
            if (!string.IsNullOrEmpty(relative))
            {
                root = relative;
                Refresh();
            }
        }
    }
}
