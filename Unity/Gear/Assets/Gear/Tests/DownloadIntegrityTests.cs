using System;
using System.IO;
using NUnit.Framework;
using Gear.Framework.Modules.Download;

namespace Gear.Tests
{
    /// <summary>
    /// 下载完整性标记测试：验证"文件存在"不再等同于"下载完成"。
    /// 纯文件 IO，不依赖 Unity 运行时。
    /// </summary>
    public class DownloadIntegrityTests
    {
        string tempDir;

        [SetUp]
        public void SetUp()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "gear-download-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); }
            catch { /* 测试清理失败不影响结论 */ }
        }

        [Test]
        public void HasCompletedDownload_MissingFile_ReturnsFalse()
        {
            Assert.IsFalse(UWRExecutor.HasCompletedDownload(Path.Combine(tempDir, "missing.bin")));
        }

        [Test]
        public void HasCompletedDownload_NoMarker_ReturnsFalse()
        {
            string file = Path.Combine(tempDir, "no-marker.bin");
            File.WriteAllBytes(file, new byte[10]);

            Assert.IsFalse(UWRExecutor.HasCompletedDownload(file),
                "没有完成标记的旧文件应重新下载/续传，不能直接跳过");
        }

        [Test]
        public void HasCompletedDownload_MatchingMarker_ReturnsTrue()
        {
            string file = Path.Combine(tempDir, "complete.bin");
            File.WriteAllBytes(file, new byte[10]);
            File.WriteAllText(file + UWRExecutor.CompletionMarkerSuffix, "10");

            Assert.IsTrue(UWRExecutor.HasCompletedDownload(file));
        }

        [Test]
        public void HasCompletedDownload_TruncatedFile_ReturnsFalse()
        {
            string file = Path.Combine(tempDir, "truncated.bin");
            File.WriteAllBytes(file, new byte[10]);
            File.WriteAllText(file + UWRExecutor.CompletionMarkerSuffix, "10");

            // 模拟下载中断：文件被截断，但标记还留着
            File.WriteAllBytes(file, new byte[4]);

            Assert.IsFalse(UWRExecutor.HasCompletedDownload(file),
                "大小与标记不一致必须判定为未完成，否则截断文件会被永久跳过");
        }

        [Test]
        public void HasCompletedDownload_CorruptMarker_ReturnsFalse()
        {
            string file = Path.Combine(tempDir, "bad-marker.bin");
            File.WriteAllBytes(file, new byte[3]);
            File.WriteAllText(file + UWRExecutor.CompletionMarkerSuffix, "not-a-number");

            Assert.IsFalse(UWRExecutor.HasCompletedDownload(file));
        }

        [Test]
        public void MarkCompleted_WritesMarkerThatPassesValidation()
        {
            string file = Path.Combine(tempDir, "legacy.bin");
            File.WriteAllBytes(file, new byte[7]);

            Assert.IsTrue(UWRExecutor.MarkCompleted(file));
            Assert.IsTrue(UWRExecutor.HasCompletedDownload(file),
                "迁移旧缓存时补写的标记应立即可用");
        }

        [Test]
        public void MarkCompleted_MissingFile_ReturnsFalse()
        {
            Assert.IsFalse(UWRExecutor.MarkCompleted(Path.Combine(tempDir, "nope.bin")));
        }

        [Test]
        public void Cancel_CleansPartialFileBeforeNotifyingThrowingSubscriber()
        {
            string file = Path.Combine(tempDir, "partial.bin");
            File.WriteAllBytes(file, new byte[10]);
            File.WriteAllText(file + UWRExecutor.CompletionMarkerSuffix, "10");

            var executor = new UWRExecutor
            {
                Uri = "https://cdn.example.com/partial.bin",
                DownloadPath = tempDir,
                DownloadToRoot = true,
            };
            executor.OnCancel += () => throw new InvalidOperationException("subscriber failure");

            Assert.IsTrue(executor.Cancel());
            Assert.IsFalse(File.Exists(file), "取消应清除不完整文件");
            Assert.IsFalse(File.Exists(file + UWRExecutor.CompletionMarkerSuffix), "取消应清除完成标记");
        }

        [TestCase(true, true)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(false, false)]
        public void InactiveExecutor_DoesNotStartNewRequests(bool pause, bool head)
        {
            // 故意不配置地址。停用状态应在配置校验和任何网络工作之前返回。
            var executor = new UWRExecutor();
            int errors = 0;
            int cancellations = 0;
            executor.OnDownloadError += (_, _) => errors++;
            executor.OnCancel += () => cancellations++;
            Assert.IsTrue(pause ? executor.Pause() : executor.Cancel());

            Assert.IsNull(head ? executor.HeadRequest() : executor.Download());

            Assert.IsFalse(executor.DidHeadReq);
            Assert.IsFalse(executor.DidError);
            Assert.AreEqual(0, errors);
            Assert.AreEqual(pause ? 0 : 1, cancellations);
        }

        [TestCase(true, true)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void Cancel_HandlesResumeMetadataAccordingToAbandonPolicy(bool abandon, bool hasPartialFile)
        {
            var executor = new UWRExecutor
            {
                Uri = "https://cdn.example.com/partial.bin",
                DownloadPath = tempDir,
                DownloadToRoot = true,
                AbandonOnFailure = abandon,
            };
            string file = executor.DownloadResultPath;
            if (hasPartialFile) File.WriteAllBytes(file, new byte[10]);
            File.WriteAllText(file + ".etag", "version-1");
            File.WriteAllText(file + UWRExecutor.CompletionMarkerSuffix, "10");

            Assert.IsTrue(executor.Cancel());
            Assert.AreEqual(!abandon, File.Exists(file));
            Assert.AreEqual(!abandon, File.Exists(file + ".etag"));
            Assert.IsFalse(File.Exists(file + UWRExecutor.CompletionMarkerSuffix));
        }

        [TestCase(4, "v1", "v1", 4)]
        [TestCase(4, "v1", "v2", 0)]
        [TestCase(4, null, "v2", 0)]
        [TestCase(11, "v1", "v1", 0)]
        public void Resume_SelectsOffsetFromCurrentFileAndValidator(int length, string localTag, string remoteTag, int expectedOffset)
        {
            var executor = CreateResumeExecutor(remoteTag);
            string path = executor.DownloadResultPath;
            File.WriteAllBytes(path, new byte[length]);
            if (localTag != null) File.WriteAllText(path + ".etag", localTag);

            Assert.IsTrue(executor.Pause());
            Assert.IsFalse(executor.Pause());
            Assert.AreEqual(length, new FileInfo(path).Length);
            Assert.IsTrue(executor.Resume());
            Assert.IsFalse(executor.Resume());
            long offset = (long)InvokeResume(executor, "GetResumeOffset");
            Assert.AreEqual(expectedOffset, offset);
            Assert.AreEqual(expectedOffset > 0, File.Exists(path));
            InvokeResume(executor, "PrepareRangeHeaders", offset, 10L - offset);
            Assert.AreEqual($"bytes={offset}-{offset + 2}", executor.RequestHeaders["Range"]);
            Assert.AreEqual(remoteTag, executor.RequestHeaders["If-Range"]);
            Assert.AreEqual(remoteTag, File.ReadAllText(path + ".etag"));
        }

        [Test]
        public void PrepareRangeHeaders_RemovesPreviousValidatorWhenRemoteHasNone()
        {
            var executor = CreateResumeExecutor(null);
            executor.RequestHeaders["If-Range"] = "obsolete";
            InvokeResume(executor, "PrepareRangeHeaders", 8L, 2L);
            Assert.AreEqual("bytes=8-9", executor.RequestHeaders["Range"]);
            Assert.IsFalse(executor.RequestHeaders.ContainsKey("If-Range"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Download_WhenDestinationIsDirectory_ReportsOneError(bool multipart)
        {
            var executor = CreateResumeExecutor(null);
            executor.MultipartDownload = multipart;
            Directory.CreateDirectory(executor.DownloadResultPath);
            string sentinel = Path.Combine(executor.DownloadResultPath, "keep.txt");
            File.WriteAllText(sentinel, "keep");
            int errors = 0;
            int successes = 0;
            bool errorFlagSet = false;
            executor.OnDownloadError += (_, _) => { errors++; errorFlagSet = executor.DidError; };
            executor.OnDownloadSuccess += () => successes++;
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error,
                new System.Text.RegularExpressions.Regex("无法启动下载.*下载目标已被目录占用"));

            Assert.IsNull(executor.Download());
            Assert.IsTrue(errorFlagSet);
            Assert.AreEqual(1, errors);
            Assert.AreEqual(0, successes);
            Assert.IsFalse(executor.IsCanceled);
            Assert.AreEqual("keep", File.ReadAllText(sentinel));
            Assert.IsFalse(UWRExecutor.HasCompletedDownload(executor.DownloadResultPath));
        }

        [Test]
        public void FileDownloader_ThrowingErrorSubscriber_PreservesFailedUriAndBatchResult()
        {
            string blocker = Path.Combine(tempDir, "blocked");
            File.WriteAllText(blocker, "keep");
            const string uri = "https://cdn.example.com/data.bin";
            var downloader = new FileDownloader(blocker, false, true, 1, true, false, false,
                new System.Collections.Generic.List<string> { uri });
            int errors = 0;
            int successes = 0;
            downloader.OnDownloadError += (_, _, _) =>
            {
                errors++;
                throw new InvalidOperationException("subscriber failure");
            };
            downloader.OnDownloadsSuccess += () => successes++;
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error,
                new System.Text.RegularExpressions.Regex("无法启动下载"));

            var result = downloader.Download();
            Assert.IsTrue(result.GetAwaiter().IsCompleted);
            Assert.IsFalse(result.GetAwaiter().GetResult());
            Assert.IsTrue(downloader.DidError);
            Assert.IsFalse(downloader.Downloading);
            Assert.AreEqual(0, downloader.NumFilesRemaining);
            Assert.AreEqual(1, errors);
            Assert.AreEqual(0, successes);
            CollectionAssert.AreEqual(new[] { uri }, downloader.IncompletedURIS);
            Assert.AreEqual("keep", File.ReadAllText(blocker));
        }

        private UWRExecutor CreateResumeExecutor(string tag)
        {
            var executor = new UWRExecutor
            {
                Uri = "https://cdn.example.com/partial.bin",
                DownloadPath = tempDir,
                DownloadToRoot = true,
            };
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(UWRExecutor).GetField("expectedSize", flags).SetValue(executor, 10L);
            typeof(UWRExecutor).GetField("chunkSize", flags).SetValue(executor, 3);
            typeof(UWRExecutor).GetField("fileETag", flags).SetValue(executor, tag);
            return executor;
        }

        private static object InvokeResume(UWRExecutor executor, string method, params object[] args) =>
            typeof(UWRExecutor).GetMethod(method, System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(executor, args);

        /// <summary>
        /// 存在性检查必须与实际写入文件名用同一个规则：DownloadMgr.skipIfExists 曾用
        /// Path.GetFileName（保留 ?query / %20），而写入侧用 GetFilenameFromUriNaively，
        /// 带签名参数的 URL 每次启动都会被判为"不存在"并重复下载。
        /// </summary>
        [TestCase("https://cdn.example.com/a/model.bundle?v=2", "model.bundle")]
        [TestCase("https://cdn.example.com/a/report%20final.png#frag", "report final.png")]
        [TestCase("https://cdn.example.com/a/b.bin", "b.bin")]
        public void NaiveFilename_Matches_What_Is_Written_To_Disk(string url, string expected)
        {
            Assert.AreEqual(expected, HTTPHelper.GetFilenameFromUriNaively(url));
        }
    }
}
