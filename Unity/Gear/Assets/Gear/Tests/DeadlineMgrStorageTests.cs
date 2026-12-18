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
        private sealed class FixedClock : IDeadlineTimeSource
        {
            public DateTime UtcNow { get; set; }
            public DateTime GetUtcNow() => UtcNow;
        }

        private static readonly string[] PrefKeys =
        {
            "GearLocal_v2_W", "GearLocal_v2_T", "GearLocal_v2_H",
            "Deadline_LastUtcTicks_v1", "Deadline_LastUtcHash_v1",
        };
        private static readonly string MarkerPath =
            Path.Combine(Application.persistentDataPath, "GearData", "state.dat");
        private static readonly string LegacyMarkerPath =
            Path.Combine(Application.persistentDataPath, "DeadlineMgr", "installed.marker");
        private static readonly DateTime DefaultNow = new DateTime(2025, 9, 22, 12, 0, 0, DateTimeKind.Utc);

        private readonly Dictionary<string, string> backupPrefs = new Dictionary<string, string>();
        private byte[] backupMarker;
        private byte[] backupLegacyMarker;
        private IDeadlineTimeSource savedTimeSource;
        private FixedClock clock;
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

            savedTimeSource = DeadlineMgr.TimeSource;
            clock = new FixedClock { UtcNow = DefaultNow };
            DeadlineMgr.TimeSource = clock;

            root = new GameObject("DeadlineMgrStorageTestRoot");
            root.SetActive(false);
            manager = root.AddComponent<DeadlineMgr>();
            probe = new GameObject("DeadlineMgrSceneProbe");
            manager.useFixedUtcOffset = true;
            manager.utcOffsetMinutes = 0;
        }

        [TearDown]
        public void TearDown()
        {
            DeadlineMgr.TimeSource = savedTimeSource;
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
            Configure("2025-09-20", "2025-09-25");
            Enforce();
            Assert.IsFalse(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.None, manager.BlockReason);
            Assert.AreEqual("2025-09-22", manager.currentDate);
            Assert.IsTrue(File.Exists(MarkerPath), "First run must create the cross-storage marker");
            Assert.IsTrue(PlayerPrefs.HasKey("GearLocal_v2_H"));
        }

        [Test]
        public void RollbackInsideWindow_UsesRecordedHighWaterDate()
        {
            Configure("2025-09-20", "2025-09-25");
            clock.UtcNow = new DateTime(2025, 9, 20, 12, 0, 0, DateTimeKind.Utc);
            DateTime future = new DateTime(2025, 9, 24, 12, 0, 0, DateTimeKind.Utc);
            SaveState(future.Ticks, WindowKey("2025-09-20", "2025-09-25"));
            Enforce();
            Assert.IsFalse(manager.IsBlocked, "A clock rollback inside the window must reuse high-water time, not falsely block");
            Assert.AreEqual("2025-09-24", manager.currentDate);
            Assert.AreEqual(future.Ticks.ToString(CultureInfo.InvariantCulture),
                PlayerPrefs.GetString("GearLocal_v2_T"));
        }

        [Test]
        public void HighWaterPastDeadline_ThenClockBack_StaysBlocked_AndSceneSurvives()
        {
            Configure("2025-09-20", "2025-09-25");
            clock.UtcNow = new DateTime(2025, 9, 20, 12, 0, 0, DateTimeKind.Utc);
            DateTime future = new DateTime(2025, 9, 26, 12, 0, 0, DateTimeKind.Utc);
            SaveState(future.Ticks, WindowKey("2025-09-20", "2025-09-25"));
            Enforce();
            Assert.IsTrue(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.OutsideWindow, manager.BlockReason);
            Assert.AreEqual("2025-09-26", manager.currentDate);
            Assert.IsTrue(probe != null, "Blocking must not purge the scene");
            Enforce();
            Assert.IsTrue(manager.IsBlocked, "Rechecking with a clock inside the window must not unlock a spent high-water record");
            Assert.AreEqual(future.Ticks.ToString(CultureInfo.InvariantCulture),
                PlayerPrefs.GetString("GearLocal_v2_T"));
        }

        [Test]
        public void WindowChange_RebuildsBaselineFromCurrentTime()
        {
            SaveState(new DateTime(2025, 9, 25, 12, 0, 0, DateTimeKind.Utc).Ticks, "2025-09-10|2025-09-30");
            Configure("2025-09-20", "2025-09-25");
            Enforce();
            Assert.IsFalse(manager.IsBlocked);
            Assert.AreEqual("2025-09-20|2025-09-25", PlayerPrefs.GetString("GearLocal_v2_W"));
            Assert.AreEqual(DefaultNow.Ticks.ToString(CultureInfo.InvariantCulture), PlayerPrefs.GetString("GearLocal_v2_T"));
            Assert.AreEqual("2025-09-22", manager.currentDate);
        }

        [Test]
        public void MissingRecordField_IsStorageAnomaly_AndSceneSurvives()
        {
            Configure("2025-09-20", "2025-09-25");
            Enforce();
            Assert.IsFalse(manager.IsBlocked);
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
            Configure("2025-09-20", "2025-09-25");
            Enforce();
            Assert.IsFalse(manager.IsBlocked);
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
            manager.deadlineDate = "2025-09-25";
            Enforce();
            Assert.IsTrue(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.InvalidConfiguration, manager.BlockReason);
            Assert.IsFalse(PlayerPrefs.HasKey("GearLocal_v2_W"));
            Assert.IsTrue(probe != null);
        }

        [Test]
        public void MissingMarker_IsRepairedWithoutBlocking()
        {
            Configure("2025-09-20", "2025-09-25");
            Enforce();
            Assert.IsFalse(manager.IsBlocked);
            Assert.IsTrue(File.Exists(MarkerPath));
            DeleteFile(MarkerPath);
            Enforce();
            Assert.IsFalse(manager.IsBlocked);
            Assert.IsTrue(File.Exists(MarkerPath), "SaveState repairs a missing marker for intact records");
        }

        [Test]
        public void ExistingMarkerWithoutRecord_IsStorageAnomaly()
        {
            Configure("2025-09-20", "2025-09-25");
            Enforce();
            Assert.IsFalse(manager.IsBlocked);
            PlayerPrefs.DeleteKey("GearLocal_v2_W");
            PlayerPrefs.DeleteKey("GearLocal_v2_T");
            PlayerPrefs.DeleteKey("GearLocal_v2_H");
            PlayerPrefs.Save();
            Enforce();
            Assert.IsTrue(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.StorageAnomaly, manager.BlockReason);
        }

        [Test]
        public void FixedOffset_CanRejectDateThatZeroOffsetWouldAllow()
        {
            Configure("2025-09-20", "2025-09-25");
            clock.UtcNow = new DateTime(2025, 9, 25, 20, 0, 0, DateTimeKind.Utc);
            Enforce();
            Assert.IsFalse(manager.IsBlocked);
            Assert.AreEqual("2025-09-25", manager.currentDate);
            manager.utcOffsetMinutes = 480;
            Enforce();
            Assert.IsTrue(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.OutsideWindow, manager.BlockReason);
            Assert.AreEqual("2025-09-26", manager.currentDate);
        }

        [Test]
        public void RespectsInjectedTimeSource_InsteadOfSystemClock()
        {
            Configure("2025-09-20", "2025-09-25");
            clock.UtcNow = new DateTime(2025, 9, 26, 12, 0, 0, DateTimeKind.Utc);
            Enforce();
            Assert.IsTrue(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.OutsideWindow, manager.BlockReason);
            Assert.AreEqual("2025-09-26", manager.currentDate);
        }

        [Test]
        public void LegacyRecord_IsMigratedAndRemoved()
        {
            PlayerPrefs.SetString("Deadline_LastUtcTicks_v1", "123");
            PlayerPrefs.SetString("Deadline_LastUtcHash_v1", "old");
            PlayerPrefs.Save();
            Configure("2025-09-20", "2025-09-25");
            Enforce();
            Assert.IsFalse(manager.IsBlocked);
            Assert.IsFalse(PlayerPrefs.HasKey("Deadline_LastUtcTicks_v1"));
            Assert.IsFalse(PlayerPrefs.HasKey("Deadline_LastUtcHash_v1"));
            Assert.IsTrue(PlayerPrefs.HasKey("GearLocal_v2_W"));
        }

        [Test]
        public void LegacyMarkerFile_IsMigratedAndRemoved()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LegacyMarkerPath));
            File.WriteAllText(LegacyMarkerPath, "legacy");
            Configure("2025-09-20", "2025-09-25");
            Enforce();
            Assert.IsFalse(manager.IsBlocked);
            Assert.IsFalse(File.Exists(LegacyMarkerPath));
            Assert.IsTrue(File.Exists(MarkerPath));
        }

        private void Configure(string start, string end)
        {
            manager.enableDateRestriction = true;
            manager.startDate = start;
            manager.deadlineDate = end;
            manager.useFixedUtcOffset = true;
            manager.utcOffsetMinutes = 0;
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

        private static string WindowKey(string start, string end) => start + "|" + end;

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
