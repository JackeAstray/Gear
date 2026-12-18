#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Gear.Framework.Modules.Download;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;

namespace Gear.Tests.PlayMode
{
    public partial class DownloadResumePlayModeTests
    {
        [UnityTest]
        public IEnumerator PauseDuringRangeRequest_PreservesFileAndResumesAtPersistedOffset()
        {
            byte[] payload = Encoding.ASCII.GetBytes("abcdefghijkl");
            string folder = Path.Combine(Path.GetTempPath(), "gear-http-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var listener = new TcpListener(IPAddress.Loopback, 0);
            var executor = new UWRExecutor
            {
                DownloadPath = folder,
                DownloadToRoot = true,
                InitialChunkSize = 4,
                AbandonOnFailure = true,
                Timeout = 10,
            };
            var stalled = new TaskCompletionSource<bool>();
            int completed = 0;
            int errors = 0;
            executor.OnDownloadSuccess += () => completed++;
            executor.OnDownloadError += (_, _) => errors++;

            try
            {
                listener.Start();
                executor.Uri = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/asset.bin";
                var server = Task.Run(() => Serve(listener, payload, stalled));
                yield return executor.HeadRequest();
                yield return null;
                if (server.IsFaulted) server.GetAwaiter().GetResult();
                Assert.IsTrue(executor.MultipartDownload, "Loopback HEAD should enable ranges");
                yield return executor.Download();
                Assert.AreEqual(4, new FileInfo(executor.DownloadResultPath).Length);

                var interrupted = executor.Download();
                Assert.IsNotNull(interrupted);
                float deadline = Time.realtimeSinceStartup + 5f;
                while (!stalled.Task.IsCompleted && !server.IsCompleted && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (server.IsFaulted) server.GetAwaiter().GetResult();
                Assert.IsTrue(stalled.Task.IsCompleted, "Expected the second range request to reach the server");
                Assert.IsTrue(executor.Pause());
                Assert.IsTrue(File.Exists(executor.DownloadResultPath), "Pause must preserve the partial file");
                Assert.AreEqual(4, new FileInfo(executor.DownloadResultPath).Length);
                Assert.IsTrue(executor.Resume());
                yield return executor.Download();
                yield return executor.Download();
                yield return null;

                Assert.IsTrue(server.IsCompleted, "Expected all scripted range requests");
                server.GetAwaiter().GetResult();
                Assert.AreEqual(0, errors);
                Assert.AreEqual(1, completed);
                Assert.IsTrue(UWRExecutor.HasCompletedDownload(executor.DownloadResultPath));
                CollectionAssert.AreEqual(payload, File.ReadAllBytes(executor.DownloadResultPath));
            }
            finally
            {
                executor.Cancel();
                listener.Stop();
                Directory.Delete(folder, true);
            }
        }

        [UnityTest]
        public IEnumerator ConcurrentDownload_CapturesFixedLoopbackWorkload()
        {
            const int count = 4;
            const int bytesPerFile = 1024 * 1024;
            var payload = new byte[bytesPerFile];
            new System.Random(42).NextBytes(payload);
            string folder = Path.Combine(Path.GetTempPath(), "gear-http-batch-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var listener = new TcpListener(IPAddress.Loopback, 0);
            FileDownloader downloader = null;
            try
            {
                listener.Start();
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                var urls = new System.Collections.Generic.List<string>(count);
                for (int i = 0; i < count; i++) urls.Add($"http://127.0.0.1:{port}/batch-{i}.bin");
                downloader = new FileDownloader(folder, false, true, count, true, false, false, urls);
                var server = Task.Run(() => ServeBatch(listener, payload, count));

                long unityBefore = Profiler.GetTotalAllocatedMemoryLong();
                long managedBefore = Profiler.GetMonoUsedSizeLong();
                long unityPeak = unityBefore;
                long managedPeak = managedBefore;
                int samples = 0;
                var timer = System.Diagnostics.Stopwatch.StartNew();
                var download = downloader.Download();
                Assert.AreEqual(count, downloader.NumThreads);
                SampleMemory();
                while (!download.GetAwaiter().IsCompleted && !server.IsFaulted && timer.Elapsed.TotalSeconds < 15)
                {
                    yield return null;
                    SampleMemory();
                }
                timer.Stop();

                if (server.IsFaulted) server.GetAwaiter().GetResult();
                Assert.IsTrue(download.GetAwaiter().IsCompleted, "Loopback batch timed out");
                Assert.IsTrue(download.GetAwaiter().GetResult());
                Assert.IsTrue(server.IsCompleted, "The server must finish sending all files");
                server.GetAwaiter().GetResult();
                Assert.AreEqual(0, downloader.NumFilesRemaining);
                using var sha = System.Security.Cryptography.SHA256.Create();
                byte[] expectedHash = sha.ComputeHash(payload);
                for (int i = 0; i < count; i++)
                {
                    string path = Path.Combine(folder, $"batch-{i}.bin");
                    Assert.IsTrue(UWRExecutor.HasCompletedDownload(path), path);
                    using var file = File.OpenRead(path);
                    CollectionAssert.AreEqual(expectedHash, sha.ComputeHash(file), path);
                }

                Debug.Log(FormattableString.Invariant(
                    $"DownloadBatch files={count} concurrency={count} bytes={count * bytesPerFile} elapsedMs={timer.Elapsed.TotalMilliseconds:F3} samples={samples} unityBeforeBytes={unityBefore} unityPeakBytes={unityPeak} managedBeforeBytes={managedBefore} managedPeakBytes={managedPeak}"));

                void SampleMemory()
                {
                    unityPeak = Math.Max(unityPeak, Profiler.GetTotalAllocatedMemoryLong());
                    managedPeak = Math.Max(managedPeak, Profiler.GetMonoUsedSizeLong());
                    samples++;
                }
            }
            finally
            {
                listener.Stop();
                if (downloader?.Downloading == true) downloader.Cancel().GetAwaiter().GetResult();
                Directory.Delete(folder, true);
            }
        }


        [UnityTest]
        public IEnumerator CancelActiveDownload_DispatchesRemainingQueue()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gear-http-cancel-active-" + Guid.NewGuid().ToString("N"));
            var listener = new TcpListener(IPAddress.Loopback, 0);
            FileDownloader downloader = null;
            try
            {
                Directory.CreateDirectory(folder);
                listener.Start();
                string origin = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
                string firstUri = origin + "/first.bin";
                string secondUri = origin + "/second.bin";
                var firstRequested = new TaskCompletionSource<bool>();
                var secondRequested = new TaskCompletionSource<bool>();
                var server = Task.Run(() =>
                {
                    using (var first = Accept(listener))
                    {
                        StringAssert.StartsWith("GET /first.bin ", ReadRequest(first));
                        firstRequested.TrySetResult(true);
                        using var second = Accept(listener);
                        StringAssert.StartsWith("GET /second.bin ", ReadRequest(second));
                        secondRequested.TrySetResult(true);
                        byte[] payload = Encoding.ASCII.GetBytes("second complete");
                        WriteResponse(second, "200 OK", payload.Length, null);
                        second.GetStream().Write(payload, 0, payload.Length);
                    }
                });
                downloader = new FileDownloader(folder, false, true, 1, true, false, false,
                    new System.Collections.Generic.List<string> { firstUri, secondUri });
                int successes = 0;
                downloader.OnDownloadsSuccess += () => successes++;
                var batch = downloader.Download();
                float deadline = Time.realtimeSinceStartup + 5f;
                while (!firstRequested.Task.IsCompleted && !server.IsFaulted && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (server.IsFaulted) server.GetAwaiter().GetResult();
                Assert.IsTrue(firstRequested.Task.IsCompleted, "The first request must reach the server before cancellation");
                Assert.AreEqual(1, downloader.NumThreads);
                Assert.IsTrue(downloader.Cancel(firstUri).GetAwaiter().GetResult());
                deadline = Time.realtimeSinceStartup + 5f;
                while (!batch.GetAwaiter().IsCompleted && !server.IsFaulted && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (server.IsFaulted) server.GetAwaiter().GetResult();
                Assert.IsTrue(batch.GetAwaiter().IsCompleted, "Canceling the active request must release a slot for the queue");
                Assert.IsFalse(batch.GetAwaiter().GetResult());
                Assert.IsFalse(downloader.DidError);
                Assert.IsTrue(secondRequested.Task.IsCompleted);
                server.GetAwaiter().GetResult();
                Assert.AreEqual(0, successes);
                Assert.AreEqual(0, downloader.NumFilesRemaining);
                Assert.AreEqual(0, downloader.NumThreads);
                CollectionAssert.AreEqual(new[] { "second.bin" }, Directory.GetFiles(folder, "*.bin").Select(Path.GetFileName).ToArray());
                Assert.AreEqual("second complete", File.ReadAllText(Path.Combine(folder, "second.bin")));
                Assert.IsTrue(UWRExecutor.HasCompletedDownload(Path.Combine(folder, "second.bin")));
            }
            finally
            {
                listener.Stop();
                if (downloader?.Downloading == true) downloader.Cancel().GetAwaiter().GetResult();
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [UnityTest]
        public IEnumerator CompletionMarkerBlocked_WholeFileReportsFailure() => VerifyBlockedMarker(false);

        [UnityTest]
        public IEnumerator ContinueAfterFailure_WaitsForOtherInFlightDownload() => VerifyContinueAfterFailure(false);

        [UnityTest]
        public IEnumerator ContinueAfterFailure_SettlesAfterSkippingCanceledTail() => VerifyContinueAfterFailure(true);

        private static IEnumerator VerifyContinueAfterFailure(bool cancelTail)
        {
            string folder = Path.Combine(Path.GetTempPath(), "gear-http-continue-" + Guid.NewGuid().ToString("N"));
            var listener = new TcpListener(IPAddress.Loopback, 0);
            var failureObserved = new TaskCompletionSource<bool>();
            FileDownloader downloader = null;
            try
            {
                Directory.CreateDirectory(folder);
                listener.Start();
                string origin = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
                string failedUri = origin + "/failed.bin";
                string otherUri = origin + "/other.bin";
                var server = Task.Run(() =>
                {
                    using var first = Accept(listener);
                    if (cancelTail)
                    {
                        StringAssert.StartsWith("GET /failed.bin ", ReadRequest(first));
                        WriteResponse(first, "404 Not Found", 0, null);
                        return;
                    }

                    using var second = Accept(listener);
                    bool failedArrivedFirst = ReadRequest(first).StartsWith("GET /failed.bin ", StringComparison.Ordinal);
                    var failed = failedArrivedFirst ? first : second;
                    var other = failedArrivedFirst ? second : first;
                    StringAssert.StartsWith(failedArrivedFirst ? "GET /other.bin " : "GET /failed.bin ", ReadRequest(second));
                    WriteResponse(failed, "404 Not Found", 0, null);
                    failed.Close();
                    if (!failureObserved.Task.Wait(TimeSpan.FromSeconds(5)))
                        throw new TimeoutException("The first download did not report its failure");
                    byte[] payload = Encoding.ASCII.GetBytes("finished");
                    WriteResponse(other, "200 OK", payload.Length, null);
                    other.GetStream().Write(payload, 0, payload.Length);
                });
                downloader = new FileDownloader(folder, false, true, cancelTail ? 1 : 2, true, true, false,
                    new System.Collections.Generic.List<string> { failedUri, otherUri });
                int errors = 0;
                int successes = 0;
                int batchCancels = 0;
                downloader.OnDownloadError += (_, _, _) =>
                {
                    errors++;
                    if (cancelTail) downloader.Cancel(otherUri).GetAwaiter().GetResult();
                    failureObserved.TrySetResult(true);
                };
                downloader.OnDownloadsSuccess += () => successes++;
                downloader.OnCancel += () => batchCancels++;
                var batch = downloader.Download();
                float deadline = Time.realtimeSinceStartup + 5f;
                while (!batch.GetAwaiter().IsCompleted && !server.IsFaulted && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (server.IsFaulted) server.GetAwaiter().GetResult();
                Assert.IsTrue(batch.GetAwaiter().IsCompleted, "Batch did not settle after the failure");
                Assert.AreEqual(!cancelTail, batch.GetAwaiter().GetResult());
                Assert.IsTrue(downloader.DidError);
                Assert.IsFalse(downloader.Downloading);
                Assert.AreEqual(0, downloader.NumFilesRemaining);
                Assert.AreEqual(0, downloader.NumThreads);
                Assert.AreEqual(1, errors);
                Assert.AreEqual(cancelTail ? 0 : 1, successes);
                Assert.AreEqual(0, batchCancels);
                CollectionAssert.AreEqual(new[] { failedUri }, downloader.IncompletedURIS);
                string path = Path.Combine(folder, "other.bin");
                if (cancelTail) Assert.IsFalse(File.Exists(path));
                else
                {
                    Assert.AreEqual("finished", File.ReadAllText(path));
                    Assert.IsTrue(UWRExecutor.HasCompletedDownload(path));
                }
            }
            finally
            {
                failureObserved.TrySetResult(false);
                listener.Stop();
                if (downloader?.Downloading == true) downloader.Cancel().GetAwaiter().GetResult();
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }


        [UnityTest]
        public IEnumerator CompletionMarkerBlocked_FinalRangeReportsFailure() => VerifyBlockedMarker(true);

        private static IEnumerator VerifyBlockedMarker(bool multipart)
        {
            byte[] payload = Encoding.ASCII.GetBytes("testdata");
            string folder = Path.Combine(Path.GetTempPath(), "gear-http-marker-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "asset.bin");
            string marker = path + UWRExecutor.CompletionMarkerSuffix;
            var listener = new TcpListener(IPAddress.Loopback, 0);
            FileDownloader downloader = null;
            try
            {
                Directory.CreateDirectory(marker);
                listener.Start();
                string uri = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/asset.bin";
                var server = Task.Run(() =>
                {
                    if (multipart)
                    {
                        using var head = Accept(listener);
                        StringAssert.StartsWith("HEAD /asset.bin ", ReadRequest(head));
                        WriteResponse(head, "200 OK", payload.Length, null);
                    }
                    if (multipart)
                    {
                        SendRange(listener, payload, 0);
                        SendRange(listener, payload, 4);
                        return;
                    }
                    using var get = Accept(listener);
                    StringAssert.StartsWith("GET /asset.bin ", ReadRequest(get));
                    WriteResponse(get, "200 OK", payload.Length, null);
                    get.GetStream().Write(payload, 0, payload.Length);
                });
                downloader = new FileDownloader
                {
                    DownloadPath = folder,
                    DownloadToRoot = true,
                    MaxConcurrency = 1,
                    AbandonOnFailure = false,
                    tryMultipartDownload = multipart,
                    MultipartChunkSize = 4,
                    Uris = new[] { uri },
                };
                int errors = 0;
                int successes = 0;
                downloader.OnDownloadError += (_, _, _) => errors++;
                downloader.OnDownloadsSuccess += () => successes++;
                var batch = downloader.Download();
                float deadline = Time.realtimeSinceStartup + 10f;
                while (!batch.GetAwaiter().IsCompleted && !server.IsFaulted && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (server.IsFaulted) server.GetAwaiter().GetResult();
                Assert.IsTrue(batch.GetAwaiter().IsCompleted, "Batch did not finish after the marker write");
                Assert.IsFalse(batch.GetAwaiter().GetResult());
                Assert.IsTrue(downloader.DidError);
                Assert.AreEqual(0, downloader.NumFilesRemaining);
                Assert.AreEqual(1, errors);
                Assert.AreEqual(0, successes);
                CollectionAssert.AreEqual(new[] { uri }, downloader.IncompletedURIS);
                CollectionAssert.AreEqual(payload, File.ReadAllBytes(path));
                Assert.IsTrue(Directory.Exists(marker));
                Assert.IsFalse(UWRExecutor.HasCompletedDownload(path));
            }
            finally
            {
                listener.Stop();
                if (downloader?.Downloading == true) downloader.Cancel().GetAwaiter().GetResult();
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [UnityTest]
        public IEnumerator TruncatedResponse_WithAbandon_ClearsPartialFile() => VerifyTruncatedResponse(true);

        [UnityTest]
        public IEnumerator TruncatedResponse_WithoutAbandon_KeepsPartialFile() => VerifyTruncatedResponse(false);

        private static IEnumerator VerifyTruncatedResponse(bool abandonOnFailure)
        {
            string folder = Path.Combine(Path.GetTempPath(), "gear-http-truncated-" + Guid.NewGuid().ToString("N"));
            var listener = new TcpListener(IPAddress.Loopback, 0);
            FileDownloader downloader = null;
            try
            {
                Directory.CreateDirectory(folder);
                listener.Start();
                string uri = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/truncated.bin";
                var server = Task.Run(() =>
                {
                    using var client = Accept(listener);
                    StringAssert.StartsWith("GET /truncated.bin ", ReadRequest(client));
                    byte[] partial = Encoding.ASCII.GetBytes("partial");
                    WriteResponse(client, "200 OK", 1024, null);
                    client.GetStream().Write(partial, 0, partial.Length);
                });
                downloader = new FileDownloader(folder, false, true, 1, abandonOnFailure, false, false,
                    new System.Collections.Generic.List<string> { uri });
                int errors = 0;
                int successes = 0;
                bool targetStateClean = false;
                bool failureIsNotUserCancellation = false;
                downloader.OnDownloadError += (_, _, _) =>
                {
                    errors++;
                    failureIsNotUserCancellation = downloader.GetExecutor(uri) is { IsCanceled: false, DidError: true };
                    string partialPath = Path.Combine(folder, "truncated.bin");
                    targetStateClean = !File.Exists(partialPath + UWRExecutor.CompletionMarkerSuffix) &&
                        (abandonOnFailure ? !File.Exists(partialPath) : File.Exists(partialPath));
                };
                downloader.OnDownloadsSuccess += () => successes++;
                var batch = downloader.Download();
                float deadline = Time.realtimeSinceStartup + 10f;
                while (!batch.GetAwaiter().IsCompleted && !server.IsFaulted && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (server.IsFaulted) server.GetAwaiter().GetResult();
                Assert.IsTrue(batch.GetAwaiter().IsCompleted, "Truncated response did not terminate the batch");
                Assert.IsFalse(batch.GetAwaiter().GetResult());
                Assert.IsTrue(downloader.DidError);
                Assert.IsFalse(downloader.Downloading);
                Assert.AreEqual(0, downloader.NumFilesRemaining);
                Assert.AreEqual(0, downloader.NumThreads);
                Assert.AreEqual(1, errors);
                Assert.IsTrue(targetStateClean, "Error subscribers must see the request released and the partial-file policy applied");
                Assert.IsTrue(failureIsNotUserCancellation, "Request failure must not be reported as user cancellation");
                Assert.AreEqual(0, successes);
                CollectionAssert.AreEqual(new[] { uri }, downloader.IncompletedURIS);
                string path = Path.Combine(folder, "truncated.bin");
                Assert.IsFalse(File.Exists(path + UWRExecutor.CompletionMarkerSuffix));
                if (abandonOnFailure) Assert.IsFalse(File.Exists(path));
                else Assert.AreEqual("partial", File.ReadAllText(path));
            }
            finally
            {
                listener.Stop();
                if (downloader?.Downloading == true) downloader.Cancel().GetAwaiter().GetResult();
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

#if UNITY_EDITOR_WIN
        [UnityTest]
        public IEnumerator LockedDestination_FailsBatchWithoutOverwritingFile()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gear-http-locked-" + Guid.NewGuid().ToString("N"));
            var listener = new TcpListener(IPAddress.Loopback, 0);
            FileDownloader downloader = null;
            try
            {
                Directory.CreateDirectory(folder);
                string destination = Path.Combine(folder, "locked.bin");
                File.WriteAllText(destination, "original");
                listener.Start();
                string uri = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/locked.bin";
                downloader = new FileDownloader(folder, false, true, 1, false, false, false,
                    new System.Collections.Generic.List<string> { uri });
                int errors = 0;
                int successes = 0;
                downloader.OnDownloadError += (_, _, _) => errors++;
                downloader.OnDownloadsSuccess += () => successes++;
                using (new FileStream(destination, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex(
                        "无法启动下载:.*locked\\.bin"));
                    var batch = downloader.Download();
                    float deadline = Time.realtimeSinceStartup + 10f;
                    while (!batch.GetAwaiter().IsCompleted && Time.realtimeSinceStartup < deadline)
                        yield return null;
                    Assert.IsTrue(batch.GetAwaiter().IsCompleted, "Locked destination did not terminate the batch");
                    Assert.IsFalse(batch.GetAwaiter().GetResult());
                }
                Assert.IsFalse(listener.Pending(), "The file handler must fail before sending a request");
                Assert.IsTrue(downloader.DidError);
                Assert.IsFalse(downloader.Downloading);
                Assert.AreEqual(0, downloader.NumFilesRemaining);
                Assert.AreEqual(0, downloader.NumThreads);
                Assert.AreEqual(1, errors);
                Assert.AreEqual(0, successes);
                CollectionAssert.AreEqual(new[] { uri }, downloader.IncompletedURIS);
                Assert.AreEqual("original", File.ReadAllText(destination));
                Assert.IsFalse(File.Exists(destination + UWRExecutor.CompletionMarkerSuffix));
            }
            finally
            {
                listener.Stop();
                if (downloader?.Downloading == true) downloader.Cancel().GetAwaiter().GetResult();
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
#endif

        private static void ServeBatch(TcpListener listener, byte[] payload, int count)
        {
            // Wait for all four requests before answering so the scheduler must fill every slot.
            var clients = new TcpClient[count];
            try
            {
                for (int i = 0; i < count; i++)
                {
                    clients[i] = Accept(listener);
                    StringAssert.StartsWith("GET /batch-", ReadRequest(clients[i]));
                }
                foreach (var client in clients)
                {
                    WriteResponse(client, "200 OK", payload.Length, null);
                    client.GetStream().Write(payload, 0, payload.Length);
                }
            }
            finally
            {
                foreach (var client in clients) client?.Dispose();
            }
        }

        private static void Serve(TcpListener listener, byte[] payload, TaskCompletionSource<bool> stalled)
        {
            using (var head = Accept(listener))
            {
                StringAssert.StartsWith("HEAD /asset.bin ", ReadRequest(head));
                WriteResponse(head, "200 OK", payload.Length, null);
            }
            SendRange(listener, payload, 0);
            using var interrupted = Accept(listener);
            AssertRange(interrupted, 4);
            stalled.TrySetResult(true);
            SendRange(listener, payload, 4);
            SendRange(listener, payload, 8);
        }

        private static TcpClient Accept(TcpListener listener)
        {
            var client = listener.AcceptTcpClient();
            client.ReceiveTimeout = 5000;
            client.SendTimeout = 5000;
            return client;
        }

        private static string ReadRequest(TcpClient client)
        {
            using var reader = new StreamReader(client.GetStream(), Encoding.ASCII, false, 1024, true);
            var headers = new StringBuilder();
            for (int i = 0; i < 32; i++)
            {
                string line = reader.ReadLine();
                if (string.IsNullOrEmpty(line)) return headers.ToString();
                headers.AppendLine(line.ToLowerInvariant().StartsWith("range:") || line.ToLowerInvariant().StartsWith("if-range:")
                    ? line.ToLowerInvariant() : line);
            }
            throw new IOException("Too many HTTP request headers");
        }

        private static void AssertRange(TcpClient client, int start)
        {
            string request = ReadRequest(client);
            StringAssert.StartsWith("GET /asset.bin ", request);
            StringAssert.Contains($"range: bytes={start}-{start + 3}", request);
            StringAssert.Contains("if-range: \"gear-v1\"", request);
        }

        private static void SendRange(TcpListener listener, byte[] payload, int start)
        {
            using var client = Accept(listener);
            AssertRange(client, start);
            WriteResponse(client, "206 Partial Content", 4, $"Content-Range: bytes {start}-{start + 3}/{payload.Length}\r\n");
            client.GetStream().Write(payload, start, 4);
        }

        private static void WriteResponse(TcpClient client, string status, int length, string extra)
        {
            byte[] headers = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: {length}\r\n" +
                $"Accept-Ranges: bytes\r\nETag: \"gear-v1\"\r\nConnection: close\r\n{extra}\r\n");
            client.GetStream().Write(headers, 0, headers.Length);
        }
    }
}
#endif
