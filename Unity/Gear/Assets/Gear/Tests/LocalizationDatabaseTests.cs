using System.Collections.Generic;
using System.Globalization;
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
        public void FormatNamed_ReplacesNamedAndFormattedArguments()
        {
            var values = new Dictionary<string, object>
            {
                { "name", "Alice" },
                { "count", 3 },
                { "value", 1234.5 },
            };

            Assert.AreEqual("Alice killed 3 enemies",
                LocalizationFormatter.FormatNamed("{name} killed {count} enemies", values, CultureInfo.InvariantCulture));
            Assert.AreEqual("1,234.5",
                LocalizationFormatter.FormatNamed("{value:N1}", values, CultureInfo.InvariantCulture));
            Assert.AreEqual("{missing}", LocalizationFormatter.FormatNamed("{missing}", values, CultureInfo.InvariantCulture));
        }

        [Test]
        public void PluralCategory_HandlesEnglishRussianAndChinese()
        {
            Assert.AreEqual("one", LocalizationFormatter.PluralCategory("en-US", 1));
            Assert.AreEqual("other", LocalizationFormatter.PluralCategory("en-US", 2));
            Assert.AreEqual("one", LocalizationFormatter.PluralCategory("ru-RU", 21));
            Assert.AreEqual("few", LocalizationFormatter.PluralCategory("ru-RU", 22));
            Assert.AreEqual("many", LocalizationFormatter.PluralCategory("ru-RU", 25));
            Assert.AreEqual("one", LocalizationFormatter.PluralCategory("ru-RU", -1));
            Assert.AreEqual("few", LocalizationFormatter.PluralCategory("ru-RU", -2));
            Assert.AreEqual("many", LocalizationFormatter.PluralCategory("ru-RU", -5));
            Assert.AreEqual("many", LocalizationFormatter.PluralCategory("ru-RU", int.MinValue));
            Assert.AreEqual("other", LocalizationFormatter.PluralCategory("zh-CN", 1));
        }

        [Test]
        public void RtlLocales_AreDetected()
        {
            LanguagesSystem system = LanguagesSystem.GetOrInstance();
            Assert.IsTrue(system.IsRtl("ar-SA"));
            Assert.IsTrue(system.IsRtl("he-IL"));
            Assert.IsFalse(system.IsRtl("en-US"));
            Assert.IsFalse(system.IsRtl("ja-JP"));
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
