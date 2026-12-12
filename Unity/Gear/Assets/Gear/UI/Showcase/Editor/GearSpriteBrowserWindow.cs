using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Gear.UI.Showcase.Editor
{
    /// <summary>
    /// 图标/Sprite 浏览器：扫描工程里的 Sprite 资产，搜索、预览并应用到选中的 Image / ImageEx。
    /// 语义参考 Evo 的 Icon Browser，但只浏览工程内已有 Sprite，不内置图标库。
    /// </summary>
    public sealed class GearSpriteBrowserWindow : EditorWindow
    {
        private const string DefaultRoot = "Assets/Gear";

        private sealed class Entry
        {
            public string Path;
            public string Name;
            public string Category;
            public Sprite Sprite;
            public Texture2D Preview;
        }

        private readonly List<Entry> entries = new List<Entry>();
        private string search = string.Empty;
        private string root = DefaultRoot;
        private Vector2 scroll;

        [MenuItem("Gear/界面/工具/图标浏览器", false, 25)]
        private static void Open()
        {
            GearSpriteBrowserWindow window = GetWindow<GearSpriteBrowserWindow>();
            window.titleContent = new GUIContent("Gear 图标浏览器");
            window.minSize = new Vector2(520f, 420f);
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

            root = EditorGUILayout.TextField("根目录", root);
            EditorGUILayout.HelpBox(
                "扫描 " + root + " 下的 Sprite；应用会写 Image.sprite（ImageEx 也兼容），可 Undo。",
                MessageType.Info);

            List<Entry> filtered = Filter();
            GUILayout.Label("共 " + entries.Count + " 个 · 显示 " + filtered.Count, EditorStyles.miniLabel);
            GUILayout.Label("选中 " + Selection.gameObjects.Length + " 个物体", EditorStyles.miniLabel);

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
            using (new EditorGUILayout.HorizontalScope("box"))
            {
                Rect previewRect = GUILayoutUtility.GetRect(48f, 48f, GUILayout.Width(48f),
                    GUILayout.Height(48f));
                if (entry.Preview == null)
                    entry.Preview = AssetPreview.GetAssetPreview(entry.Sprite);
                if (entry.Preview == null)
                    entry.Preview = AssetPreview.GetMiniThumbnail(entry.Sprite);
                if (entry.Preview != null)
                    GUI.DrawTexture(previewRect, entry.Preview, ScaleMode.ScaleToFit, true);
                else
                    EditorGUI.DrawRect(previewRect, new Color(0.18f, 0.18f, 0.18f, 1f));

                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField(entry.Name, EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(entry.Path, EditorStyles.miniLabel);
                }

                if (GUILayout.Button("选中", GUILayout.Width(48f))) Ping(entry.Sprite);
                if (GUILayout.Button("应用", GUILayout.Width(50f))) ApplySprite(entry.Sprite);
            }
        }

        private void Refresh()
        {
            entries.Clear();
            if (!AssetDatabase.IsValidFolder(root))
            {
                Debug.LogWarning("[GearSpriteBrowser] 目录不存在：" + root);
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Sprite", new[] { root });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite == null)
                {
                    Object[] representations = AssetDatabase.LoadAllAssetRepresentationsAtPath(path);
                    for (int r = 0; r < representations.Length; r++)
                    {
                        if (representations[r] is Sprite subSprite)
                        {
                            sprite = subSprite;
                            break;
                        }
                    }
                }

                if (sprite == null) continue;

                string relative = path.StartsWith(root + "/") ? path.Substring(root.Length + 1) : path;
                string directory = Path.GetDirectoryName(relative);
                string category = string.IsNullOrEmpty(directory) ? "未分类" : directory.Replace('\\', '/');
                if (category.Contains("/")) category = category.Substring(0, category.IndexOf('/'));

                entries.Add(new Entry
                {
                    Path = path,
                    Name = sprite.name,
                    Category = category,
                    Sprite = sprite,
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

        private static void ApplySprite(Sprite sprite)
        {
            if (sprite == null) return;

            GameObject[] selected = Selection.gameObjects;
            int applied = 0;
            for (int i = 0; i < selected.Length; i++)
            {
                GameObject go = selected[i];
                if (go == null) continue;

                Image image = go.GetComponent<Image>();
                if (image == null) image = go.GetComponentInChildren<Image>(true);
                if (image == null) continue;

                Undo.RecordObject(image, "Apply Gear Sprite");
                image.sprite = sprite;
                EditorUtility.SetDirty(image);
                applied++;
            }

            if (applied > 0)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                Debug.Log("[GearSpriteBrowser] 已应用 " + sprite.name + " 到 " + applied + " 个 Image。");
            }
        }

        private static void Ping(Object target)
        {
            Selection.activeObject = target;
            EditorGUIUtility.PingObject(target);
        }

        private void PickRoot()
        {
            string absolute = EditorUtility.OpenFolderPanel("选择 Sprite 根目录", string.Empty, string.Empty);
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
