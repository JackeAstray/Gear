using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Gear.UI.Showcase.Editor
{
    /// <summary>
    /// Sprite/纹理优化器：扫描目录或选中纹理，批量改 FilterMode / Aniso / Mipmap / MaxSize / 压缩。
    /// 只处理 Texture2D 导入设置；应用前二次确认，且会触发 SaveAndReimport（不可 Undo）。
    /// </summary>
    public sealed class GearSpriteOptimizerWindow : EditorWindow
    {
        private const string DefaultRoot = "Assets/Gear";

        private sealed class Entry
        {
            public string Path;
            public string Name;
            public Texture2D Texture;
            public TextureImporter Importer;
            public Texture2D Preview;
        }

        private readonly List<Entry> entries = new List<Entry>();
        private string root = DefaultRoot;
        private Vector2 scroll;

        private FilterMode filterMode = FilterMode.Bilinear;
        private int anisoLevel = 1;
        private bool mipmapEnabled;
        private int maxTextureSize = 2048;
        private TextureImporterCompression compression = TextureImporterCompression.CompressedHQ;

        [MenuItem("Gear/界面/工具/Sprite 优化器", false, 26)]
        private static void Open()
        {
            GearSpriteOptimizerWindow window = GetWindow<GearSpriteOptimizerWindow>();
            window.titleContent = new GUIContent("Gear Sprite 优化器");
            window.minSize = new Vector2(520f, 440f);
            window.Show();
        }

        private void OnGUI()
        {
            root = EditorGUILayout.TextField("根目录", root);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("扫描目录")) ScanFolder();
                if (GUILayout.Button("扫描选中纹理")) ScanSelection();
                if (GUILayout.Button("清空")) entries.Clear();
            }

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("目标导入设置", EditorStyles.boldLabel);
            filterMode = (FilterMode)EditorGUILayout.EnumPopup("Filter Mode", filterMode);
            anisoLevel = EditorGUILayout.IntSlider("Aniso Level", anisoLevel, 0, 16);
            mipmapEnabled = EditorGUILayout.Toggle("Mipmap", mipmapEnabled);
            maxTextureSize = EditorGUILayout.IntPopup("Max Size", maxTextureSize,
                new[] { "256", "512", "1024", "2048", "4096", "8192" },
                new[] { 256, 512, 1024, 2048, 4096, 8192 });
            compression = (TextureImporterCompression)EditorGUILayout.EnumPopup("Compression", compression);

            EditorGUILayout.HelpBox(
                "应用会修改 TextureImporter 并 SaveAndReimport，无法 Undo。建议先扫描、确认列表后再应用。",
                MessageType.Warning);

            if (GUILayout.Button("应用到 " + entries.Count + " 个纹理", GUILayout.Height(24f)))
                Apply();

            EditorGUILayout.Space(6f);
            GUILayout.Label("已扫描 " + entries.Count, EditorStyles.miniLabel);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            for (int i = 0; i < entries.Count; i++)
                DrawEntry(entries[i]);
            EditorGUILayout.EndScrollView();
        }

        private void DrawEntry(Entry entry)
        {
            using (new EditorGUILayout.HorizontalScope("box"))
            {
                Rect previewRect = GUILayoutUtility.GetRect(40f, 40f, GUILayout.Width(40f),
                    GUILayout.Height(40f));
                if (entry.Preview == null)
                    entry.Preview = AssetPreview.GetAssetPreview(entry.Texture);
                if (entry.Preview != null)
                    GUI.DrawTexture(previewRect, entry.Preview, ScaleMode.ScaleToFit, true);
                else
                    EditorGUI.DrawRect(previewRect, new Color(0.18f, 0.18f, 0.18f, 1f));

                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField(entry.Name, EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(entry.Path, EditorStyles.miniLabel);
                }

                TextureImporter importer = entry.Importer;
                if (importer != null)
                {
                    GUILayout.Label(
                        importer.textureType + " · " + importer.filterMode + " · " +
                        (importer.mipmapEnabled ? "mip" : "no-mip"),
                        EditorStyles.miniLabel, GUILayout.Width(190f));
                }

                if (GUILayout.Button("选中", GUILayout.Width(48f))) Ping(entry.Texture);
            }
        }

        private void ScanFolder()
        {
            entries.Clear();
            if (!AssetDatabase.IsValidFolder(root))
            {
                Debug.LogWarning("[GearSpriteOptimizer] 目录不存在：" + root);
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { root });
            for (int i = 0; i < guids.Length; i++)
                AddTexture(AssetDatabase.GUIDToAssetPath(guids[i]));

            Repaint();
        }

        private void ScanSelection()
        {
            entries.Clear();
            Object[] selected = Selection.objects;
            for (int i = 0; i < selected.Length; i++)
            {
                string path = AssetDatabase.GetAssetPath(selected[i]);
                if (!string.IsNullOrEmpty(path)) AddTexture(path);
            }

            Repaint();
        }

        private void AddTexture(string path)
        {
            if (string.IsNullOrEmpty(path)) return;

            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;

            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null) return;

            entries.Add(new Entry
            {
                Path = path,
                Name = texture.name,
                Texture = texture,
                Importer = importer,
            });
        }

        private void Apply()
        {
            if (entries.Count == 0) return;

            bool confirmed = EditorUtility.DisplayDialog("Gear Sprite 优化器",
                "将修改 " + entries.Count + " 个纹理的导入设置，并触发重新导入。此操作无法 Undo。", "应用", "取消");
            if (!confirmed) return;

            int changed = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                TextureImporter importer = entries[i].Importer;
                if (importer == null) continue;

                importer.filterMode = filterMode;
                importer.anisoLevel = anisoLevel;
                importer.mipmapEnabled = mipmapEnabled;
                importer.maxTextureSize = maxTextureSize;
                importer.textureCompression = compression;
                importer.SaveAndReimport();
                changed++;
            }

            AssetDatabase.Refresh();
            Debug.Log("[GearSpriteOptimizer] 已处理 " + changed + " 个纹理。");
        }

        private static void Ping(Object target)
        {
            Selection.activeObject = target;
            EditorGUIUtility.PingObject(target);
        }
    }
}
