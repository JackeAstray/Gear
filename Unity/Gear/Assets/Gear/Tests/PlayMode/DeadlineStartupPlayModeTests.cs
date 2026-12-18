using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Gear.Framework.Modules;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Gear.Tests.PlayMode
{
    public sealed class DeadlineStartupPlayModeTests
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

        private readonly Dictionary<string, string> backupPrefs = new Dictionary<string, string>();
        private byte[] backupMarker;
        private byte[] backupLegacyMarker;
        private IDeadlineTimeSource savedTimeSource;
        private FixedClock clock;
        private GameObject root;
        private GameObject probe;
        private DeadlineMgr manager;

        [UnitySetUp]
        public IEnumerator SetUp()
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
            clock = new FixedClock();
            DeadlineMgr.TimeSource = clock;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            DeadlineMgr.TimeSource = savedTimeSource;
            if (root != null) UnityEngine.Object.Destroy(root);
            if (probe != null) UnityEngine.Object.Destroy(probe);
            var notices = UnityEngine.Object.FindObjectsByType<Canvas>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < notices.Length; i++)
                if (notices[i] != null && notices[i].name == "[SystemNotice]")
                    UnityEngine.Object.Destroy(notices[i].gameObject);
            yield return null;
            foreach (string key in PrefKeys) PlayerPrefs.DeleteKey(key);
            foreach (var pair in backupPrefs) PlayerPrefs.SetString(pair.Key, pair.Value);
            PlayerPrefs.Save();
            RestoreFile(MarkerPath, backupMarker);
            RestoreFile(LegacyMarkerPath, backupLegacyMarker);
            backupPrefs.Clear();
        }

        [UnityTest]
        public IEnumerator Start_InsideWindow_WritesBaselineAndAllows()
        {
            manager = CreateManager("2025-09-20", "2025-09-25", new DateTime(2025, 9, 22, 12, 0, 0, DateTimeKind.Utc));
            root.SetActive(true);
            yield return null;
            Assert.IsFalse(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.None, manager.BlockReason);
            Assert.AreEqual("2025-09-22", manager.currentDate);
            Assert.IsTrue(File.Exists(MarkerPath));
            Assert.IsTrue(probe != null);
        }

        [UnityTest]
        public IEnumerator Start_AfterSpentHighWater_BlocksAndKeepsSceneWithNotice()
        {
            manager = CreateManager("2025-09-20", "2025-09-25", new DateTime(2025, 9, 20, 12, 0, 0, DateTimeKind.Utc));
            SaveState(new DateTime(2025, 9, 26, 12, 0, 0, DateTimeKind.Utc).Ticks, "2025-09-20|2025-09-25");
            root.SetActive(true);
            yield return null;
            Assert.IsTrue(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.OutsideWindow, manager.BlockReason);
            Assert.IsTrue(probe != null, "Startup failure must not destroy scene roots");
            Assert.IsTrue(HasNotice(), "A lockout overlay should be shown in play mode");
        }

        [UnityTest]
        public IEnumerator Start_WithMarkerMismatch_BlocksAsStorageAnomaly()
        {
            manager = CreateManager("2025-09-20", "2025-09-25", new DateTime(2025, 9, 22, 12, 0, 0, DateTimeKind.Utc));
            SaveState(new DateTime(2025, 9, 22, 12, 0, 0, DateTimeKind.Utc).Ticks, "2025-09-20|2025-09-25");
            File.WriteAllText(MarkerPath, "0");
            root.SetActive(true);
            yield return null;
            Assert.IsTrue(manager.IsBlocked);
            Assert.AreEqual(DeadlineBlockReason.StorageAnomaly, manager.BlockReason);
            Assert.IsTrue(probe != null);
            Assert.IsTrue(HasNotice());
        }

        private DeadlineMgr CreateManager(string start, string end, DateTime nowUtc)
        {
            clock.UtcNow = nowUtc;
            root = new GameObject("DeadlineStartupProbeRoot");
            root.SetActive(false);
            manager = root.AddComponent<DeadlineMgr>();
            manager.enableDateRestriction = true;
            manager.startDate = start;
            manager.deadlineDate = end;
            manager.useFixedUtcOffset = true;
            manager.utcOffsetMinutes = 0;
            probe = new GameObject("DeadlineStartupSceneProbe");
            return manager;
        }

        private void SaveState(long ticks, string windowKey)
        {
            typeof(DeadlineMgr)
                .GetMethod("SaveState", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(manager, new object[] { ticks, windowKey });
        }

        private static bool HasNotice()
        {
            var canvases = UnityEngine.Object.FindObjectsByType<Canvas>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < canvases.Length; i++)
                if (canvases[i] != null && canvases[i].name == "[SystemNotice]") return true;
            return false;
        }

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
