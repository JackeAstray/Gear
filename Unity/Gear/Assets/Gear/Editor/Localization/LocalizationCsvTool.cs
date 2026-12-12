using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Gear.Framework.Runtime.Languages;

namespace Gear.EditorTools.Localization
{
    /// <summary>翻译工作流：LocalizationTable 与 CSV 互导。</summary>
    public static class LocalizationCsvTool
    {
        private const string Folder = "Assets/Gear/Resources/Localization";

        [MenuItem("Gear/Localization/Export CSV...")]
        public static void Export()
        {
            string path = EditorUtility.SaveFilePanel("Export Localization CSV", "", "localization.csv", "csv");
            if (string.IsNullOrEmpty(path)) return;

            var tables = LoadTables();
            var locales = new List<string>(tables.Keys);
            locales.Sort(StringComparer.OrdinalIgnoreCase);

            var keys = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var table in tables.Values)
            {
                for (int i = 0; i < table.Entries.Count; i++)
                {
                    string key = table.Entries[i]?.key;
                    if (!string.IsNullOrEmpty(key) && seen.Add(key)) keys.Add(key);
                }
            }

            var text = new StringBuilder();
            text.Append("Key");
            for (int i = 0; i < locales.Count; i++) text.Append(',').Append(Escape(locales[i]));
            text.AppendLine();

            for (int k = 0; k < keys.Count; k++)
            {
                text.Append(Escape(keys[k]));
                for (int i = 0; i < locales.Count; i++)
                {
                    tables[locales[i]].TryGet(keys[k], out string value);
                    text.Append(',').Append(Escape(value ?? string.Empty));
                }
                text.AppendLine();
            }

            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
            Debug.Log("[Localization] CSV 导出完成: " + path);
        }

        [MenuItem("Gear/Localization/Import CSV...")]
        public static void Import()
        {
            string path = EditorUtility.OpenFilePanel("Import Localization CSV", "", "csv");
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length == 0) return;

            List<string> header = ParseLine(lines[0]);
            if (header.Count < 2) return;

            var entriesByLocale = new Dictionary<string, List<LocalizationEntry>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < header.Count; i++)
                entriesByLocale[LocalizationDatabase.NormalizeLocale(header[i])] = new List<LocalizationEntry>();

            for (int line = 1; line < lines.Length; line++)
            {
                if (string.IsNullOrWhiteSpace(lines[line])) continue;
                List<string> cells = ParseLine(lines[line]);
                if (cells.Count == 0) continue;
                string key = cells[0];
                if (string.IsNullOrEmpty(key)) continue;

                for (int i = 1; i < header.Count; i++)
                {
                    string locale = LocalizationDatabase.NormalizeLocale(header[i]);
                    if (!entriesByLocale.TryGetValue(locale, out List<LocalizationEntry> list)) continue;
                    list.Add(new LocalizationEntry
                    {
                        key = key,
                        text = i < cells.Count ? cells[i] : string.Empty,
                    });
                }
            }

            foreach (var pair in entriesByLocale)
            {
                string assetPath = Folder + "/" + pair.Key + ".asset";
                var table = AssetDatabase.LoadAssetAtPath<LocalizationTable>(assetPath);
                TMPro.TMP_FontAsset font = table != null ? table.Font : null;
                if (table == null) table = ScriptableObject.CreateInstance<LocalizationTable>();
                table.SetEntries(pair.Key, pair.Value);
                table.SetFont(font);
                if (AssetDatabase.LoadAssetAtPath<LocalizationTable>(assetPath) == null)
                    AssetDatabase.CreateAsset(table, assetPath);
                else
                    EditorUtility.SetDirty(table);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Localization] CSV 导入完成");
        }

        private static Dictionary<string, LocalizationTable> LoadTables()
        {
            var result = new Dictionary<string, LocalizationTable>(StringComparer.OrdinalIgnoreCase);
            string[] guids = AssetDatabase.FindAssets("t:LocalizationTable", new[] { Folder });
            for (int i = 0; i < guids.Length; i++)
            {
                var table = AssetDatabase.LoadAssetAtPath<LocalizationTable>(AssetDatabase.GUIDToAssetPath(guids[i]));
                if (table != null) result[LocalizationDatabase.NormalizeLocale(table.Locale)] = table;
            }
            return result;
        }

        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            if (value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static List<string> ParseLine(string line)
        {
            var cells = new List<string>();
            if (line == null) return cells;

            var value = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { value.Append('"'); i++; }
                        else quoted = false;
                    }
                    else value.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == ',') { cells.Add(value.ToString()); value.Length = 0; }
                else value.Append(c);
            }
            cells.Add(value.ToString());
            return cells;
        }
    }
}
