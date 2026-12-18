using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Gear.Framework.Modules;
using NUnit.Framework;
using UnityEngine;

namespace Gear.Tests
{
    public sealed class DeadlineMgrStorageTests
    {
        private static readonly string[] PrefKeys =
        {
            "GearLocal_v2_W", "GearLocal_v2_T", "GearLocal_v2_H",
            "Deadline_LastUtcTicks_v1", "Deadline_LastUtcHash_v1",
        };
        private static readonly string MarkerPath =
            Path.Combine(Application.persistentDataPath, "GearData", "state.dat");
        private static readonly string LegacyMarkerPath =
            Path.Combine(Application.persistentDataPath, "DeadlineMgr", "installed.marker");

        private readonly Dictionary<string, string> backupPrefs = new Dictionary<string, string>();
        private byte[] backupMarker;
        private byte[] backupLegacyMarker;
        private GameObject root;
        private GameObject probe;
        private DeadlineMgr manager;

        [SetUp]
        public void SetUp()
        {
            backupPrefs.Clear();
            foreach (string key in PrefKeys)
            {
                if (PlayerPrefs.HasKey(key)) backupPrefs[key] = PlayerPrefs.GetString(key);
                PlayerPrefs.DeleteKey(key);
            }
            PlayerPrefs.Save();
            backupMarker = File.Exists(MarkerPath) ? File.ReadAllBytes(MarkerPath) : null;
            backupLegacyMarker = File.Exists(LegacyMarkerPath) ? File.ReadAllBytes(LegacyMarkerPath) : null;
            DeleteFile(MarkerPath);
            DeleteFile(LegacyMarkerPath);

            root = new GameObject("DeadlineMgrStorageTestRoot");
            root.SetActive(false);
            manager = root.AddComponent<DeadlineMgr>();
            probe = new GameObject("DeadlineMgrSceneProbe");
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            if (probe != null) UnityEngine.Object.DestroyImmediate(probe);
            foreach (string key in PrefKeys) PlayerPrefs.DeleteKey(key);
            foreach (var pair in backupPrefs) PlayerPrefs.SetString(pair.Key, pair.Value);
            PlayerPrefs.Save();
            RestoreFile(MarkerPath, backupMarker);
            RestoreFile(LegacyMarkerPath, backupLegacyMarker);
            backupPrefs.Clear();
        }

        [Test]
        public void FirstRun_InsideWindow_WritesBaselineAndAllows()
        {
            DateTime today = DateTime.Now.Date;
            Configure(today.AddDays(-1), today.AddDays(1));
            Enforce();
            Assert.IsFalse(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.None, manager.BlockReason);
            Assert.AreEqual(Format(today), manager.currentDate);
            Assert.IsTrue(File.Exists(MarkerPath), "First run must create the cross-storage marker");
            Assert.IsTrue(PlayerPrefs.HasKey("GearLocal_v2_H"));
        }

        [Test]
        public void RollbackInsideWindow_UsesRecordedHighWaterDate()
        {
            DateTime today = DateTime.Now.Date;
            DateTime start = today.AddDays(-5);
            DateTime end = today.AddDays(10);
            Configure(start, end);
            DateTime future = DateTime.UtcNow.AddDays(2);
            SaveState(future.Ticks, WindowKey(start, end));
            Enforce();
            Assert.IsFalse(manager.IsBlocked, "A clock rollback inside the window must reuse high-water time, not falsely block");
            Assert.AreEqual(Format(EffectiveLocalDate(future)), manager.currentDate);
            Assert.AreEqual(future.Ticks.ToString(CultureInfo.InvariantCulture),
                PlayerPrefs.GetString("GearLocal_v2_T"));
        }

        [Test]
        public void HighWaterPastDeadline_ThenClockBack_StaysBlocked_AndSceneSurvives()
        {
            DateTime today = DateTime.Now.Date;
            DateTime start = today.AddDays(-10);
            DateTime end = today.AddDays(2);
            Configure(start, end);
            DateTime future = DateTime.UtcNow.AddDays(5);
            SaveState(future.Ticks, WindowKey(start, end));
            Enforce();
            Assert.IsTrue(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.OutsideWindow, manager.BlockReason);
            Assert.AreEqual(Format(EffectiveLocalDate(future)), manager.currentDate);
            Assert.IsTrue(probe != null, "Blocking must not purge the scene");
            Enforce();
            Assert.IsTrue(manager.IsBlocked, "Rechecking with a clock inside the window must not unlock a spent high-water record");
            Assert.AreEqual(future.Ticks.ToString(CultureInfo.InvariantCulture),
                PlayerPrefs.GetString("GearLocal_v2_T"));
        }

        [Test]
        public void WindowChange_RebuildsBaselineFromCurrentTime()
        {
            DateTime today = DateTime.Now.Date;
            DateTime oldStart = today.AddDays(-10);
            DateTime oldEnd = today.AddDays(10);
            DateTime highWater = DateTime.UtcNow.AddDays(3);
            SaveState(highWater.Ticks, WindowKey(oldStart, oldEnd));
            Configure(today.AddDays(-1), today.AddDays(1));
            Enforce();
            Assert.IsFalse(manager.IsBlocked);
            Assert.AreEqual(WindowKey(today.AddDays(-1), today.AddDays(1)), PlayerPrefs.GetString("GearLocal_v2_W"));
            long saved = long.Parse(PlayerPrefs.GetString("GearLocal_v2_T"), CultureInfo.InvariantCulture);
            Assert.Less(saved, highWater.Ticks, "A new authorization window rebuilds the baseline from current time");
        }

        [Test]
        public void MissingRecordField_IsStorageAnomaly_AndSceneSurvives()
        {
            DateTime today = DateTime.Now.Date;
            Configure(today.AddDays(-1), today.AddDays(1));
            Enforce();
            PlayerPrefs.DeleteKey("GearLocal_v2_H");
            PlayerPrefs.Save();
            Enforce();
            Assert.IsTrue(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.StorageAnomaly, manager.BlockReason);
            Assert.IsTrue(probe != null);
        }

        [Test]
        public void MarkerMismatch_IsStorageAnomaly()
        {
            DateTime today = DateTime.Now.Date;
            Configure(today.AddDays(-1), today.AddDays(1));
            Enforce();
            File.WriteAllText(MarkerPath, "0");
            Enforce();
            Assert.IsTrue(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.StorageAnomaly, manager.BlockReason);
        }

        [Test]
        public void InvalidDateConfiguration_IsReportedInsteadOfSkipped()
        {
            manager.enableDateRestriction = true;
            manager.startDate = "not-a-date";
            manager.deadlineDate = Format(DateTime.Now.Date);
            Enforce();
            Assert.IsTrue(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.InvalidConfiguration, manager.BlockReason);
            Assert.IsFalse(PlayerPrefs.HasKey("GearLocal_v2_W"));
            Assert.IsTrue(probe != null);
        }

        [Test]
        public void MissingMarker_IsRepairedWithoutBlocking()
        {
            DateTime today = DateTime.Now.Date;
            Configure(today.AddDays(-1), today.AddDays(1));
            Enforce();
            Assert.IsTrue(File.Exists(MarkerPath));
            DeleteFile(MarkerPath);
            Enforce();
            Assert.IsFalse(manager.IsBlocked);
            Assert.IsTrue(File.Exists(MarkerPath), "SaveState repairs a missing marker for intact records");
        }

        [Test]
        public void ExistingMarkerWithoutRecord_IsStorageAnomaly()
        {
            DateTime today = DateTime.Now.Date;
            Configure(today.AddDays(-1), today.AddDays(1));
            Enforce();
            PlayerPrefs.DeleteKey("GearLocal_v2_W");
            PlayerPrefs.DeleteKey("GearLocal_v2_T");
            PlayerPrefs.DeleteKey("GearLocal_v2_H");
            PlayerPrefs.Save();
            Enforce();
            Assert.IsTrue(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.StorageAnomaly, manager.BlockReason);
        }

        private void Configure(DateTime start, DateTime end)
        {
            manager.enableDateRestriction = true;
            manager.startDate = Format(start);
            manager.deadlineDate = Format(end);
        }

        private void Enforce()
        {
            typeof(DeadlineMgr)
                .GetMethod("EnforceDateRestriction", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(manager, null);
        }

        private void SaveState(long ticks, string windowKey)
        {
            typeof(DeadlineMgr)
                .GetMethod("SaveState", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(manager, new object[] { ticks, windowKey });
        }

        private static string Format(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static string WindowKey(DateTime start, DateTime end) => Format(start) + "|" + Format(end);

        private static DateTime EffectiveLocalDate(DateTime utc) =>
            DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().Date;

        private static void DeleteFile(string path)
        {
            if (File.Exists(path)) File.Delete(path);
        }

        private static void RestoreFile(string path, byte[] contents)
        {
            DeleteFile(path);
            if (contents == null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, contents);
        }
    }
}
