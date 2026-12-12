using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Gear.Framework.Runtime.Languages;

namespace Gear.Tests
{
    public class LocalizationDatabaseTests
    {
        private readonly List<LocalizationTable> tables = new List<LocalizationTable>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < tables.Count; i++)
            {
                if (tables[i] != null) Object.DestroyImmediate(tables[i]);
            }
            tables.Clear();
        }

        private LocalizationTable Table(string locale, params (string key, string text)[] entries)
        {
            var table = ScriptableObject.CreateInstance<LocalizationTable>();
            var list = new List<LocalizationEntry>();
            for (int i = 0; i < entries.Length; i++)
                list.Add(new LocalizationEntry { key = entries[i].key, text = entries[i].text });
            table.SetEntries(locale, list);
            tables.Add(table);
            return table;
        }

        [Test]
        public void Get_UsesFallbackChain()
        {
            var db = new LocalizationDatabase();
            db.SetTable(Table("zh-CN", ("ui.start", "开始")));
            db.SetTable(Table("en-US", ("ui.other", "Other")));

            Assert.AreEqual("开始", db.Get("ui.start", new[] { "en-US", "zh-CN" }));
            Assert.AreEqual("Other", db.Get("ui.other", new[] { "en-US", "zh-CN" }));
            Assert.IsNull(db.Get("missing", new[] { "en-US", "zh-CN" }));
        }

        [Test]
        public void Format_ComposesArgumentsAndKeepsTextOnBadFormat()
        {
            var db = new LocalizationDatabase();
            db.SetTable(Table("en-US", ("kill", "Killed {0} enemies"), ("bad", "Broken {")));

            Assert.AreEqual("Killed 3 enemies", db.Format("kill", new[] { "en-US" }, 3));
            Assert.AreEqual("Broken {", db.Format("bad", new[] { "en-US" }, 1));
        }

        [Test]
        public void Resources_LoadsPerLocaleTables()
        {
            LocalizationTable[] tables = Resources.LoadAll<LocalizationTable>("Localization");
            Assert.GreaterOrEqual(tables.Length, 4);
        }

        [Test]
        public void Locale_IsNormalized()
        {
            var db = new LocalizationDatabase();
            db.SetTable(Table("ZH_cn", ("ui.start", "start")));

            Assert.IsTrue(db.HasLocale("zh-CN"));
            Assert.AreEqual("start", db.Get("ui.start", new[] { "zh-cn" }));
        }
    }
}
