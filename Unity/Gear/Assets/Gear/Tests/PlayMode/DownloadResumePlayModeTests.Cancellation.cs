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
using UnityEngine.TestTools;

namespace Gear.Tests.PlayMode
{
    public partial class DownloadResumePlayModeTests
    {
        [UnityTest]
        public IEnumerator CancelActiveDownload_WithTwoSlots_UsesOnlyReleasedSlot()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gear-http-cancel-slot-" + Guid.NewGuid().ToString("N"));
            var listener = new TcpListener(IPAddress.Loopback, 0);
            FileDownloader downloader = null;
            var releaseResponses = new TaskCompletionSource<bool>();
            try
            {
                Directory.CreateDirectory(folder);
                listener.Start();
                string origin = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
                string[] uris = { origin + "/one.bin", origin + "/two.bin", origin + "/three.bin" };
                var firstTwoArrived = new TaskCompletionSource<bool>();
                var thirdArrived = new TaskCompletionSource<bool>();
                var server = Task.Run(() =>
                {
                    var clients = new TcpClient[3];
                    try
                    {
                        clients[0] = Accept(listener);
                        clients[1] = Accept(listener);
                        var requests = new[] { ReadRequest(clients[0]), ReadRequest(clients[1]) };
                        bool firstIsCanceled = requests[0].StartsWith("GET /one.bin ", StringComparison.Ordinal);
                        StringAssert.StartsWith(firstIsCanceled ? "GET /two.bin " : "GET /one.bin ", requests[1]);
                        if (!firstIsCanceled) StringAssert.StartsWith("GET /two.bin ", requests[0]);
                        var remaining = clients[firstIsCanceled ? 1 : 0];
                        firstTwoArrived.TrySetResult(true);
                        clients[2] = Accept(listener);
                        string thirdRequest = ReadRequest(clients[2]);
                        StringAssert.StartsWith("GET /three.bin ", thirdRequest);
                        thirdArrived.TrySetResult(true);
                        if (!releaseResponses.Task.Wait(TimeSpan.FromSeconds(5)) || !releaseResponses.Task.Result) return;
                        for (int i = 1; i <= 2; i++)
                        {
                            byte[] payload = Encoding.ASCII.GetBytes(i == 1 ? "two complete" : "three complete");
                            var client = i == 1 ? remaining : clients[2];
                            WriteResponse(client, "200 OK", payload.Length, null);
                            client.GetStream().Write(payload, 0, payload.Length);
                        }
                    }
                    finally
                    {
                        foreach (var client in clients) client?.Dispose();
                    }
                });
                downloader = new FileDownloader(folder, false, true, 2, true, false, false,
                    new System.Collections.Generic.List<string>(uris));
                var batch = downloader.Download();
                float deadline = Time.realtimeSinceStartup + 5f;
                while (!firstTwoArrived.Task.IsCompleted && !server.IsFaulted && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (server.IsFaulted) server.GetAwaiter().GetResult();
                Assert.IsTrue(firstTwoArrived.Task.IsCompleted, "Both concurrency slots must be occupied before cancellation");
                Assert.AreEqual(2, downloader.NumThreads);
                Assert.IsTrue(downloader.Cancel(uris[0]).GetAwaiter().GetResult());
                deadline = Time.realtimeSinceStartup + 5f;
                while (!thirdArrived.Task.IsCompleted && !server.IsFaulted && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (server.IsFaulted) server.GetAwaiter().GetResult();
                Assert.IsTrue(thirdArrived.Task.IsCompleted, "The queued request must fill the free slot");
                Assert.AreEqual(2, downloader.NumThreads);
                releaseResponses.TrySetResult(true);
                while (!batch.GetAwaiter().IsCompleted && !server.IsFaulted && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (server.IsFaulted) server.GetAwaiter().GetResult();
                Assert.IsTrue(thirdArrived.Task.IsCompleted, "The queue should use the slot released by cancellation");
                Assert.IsTrue(batch.GetAwaiter().IsCompleted, "The second active request and queued request should settle");
                Assert.IsFalse(batch.GetAwaiter().GetResult());
                server.GetAwaiter().GetResult();
                Assert.IsFalse(downloader.DidError);
                Assert.AreEqual(0, downloader.NumFilesRemaining);
                Assert.AreEqual(0, downloader.NumThreads);
                Assert.AreEqual("two complete", File.ReadAllText(Path.Combine(folder, "two.bin")));
                Assert.AreEqual("three complete", File.ReadAllText(Path.Combine(folder, "three.bin")));
                Assert.IsFalse(File.Exists(Path.Combine(folder, "one.bin")));
                CollectionAssert.AreEquivalent(new[] { "two.bin", "three.bin" },
                    Directory.GetFiles(folder, "*.bin").Select(Path.GetFileName).ToArray());
            }
            finally
            {
                releaseResponses.TrySetResult(false);
                listener.Stop();
                if (downloader?.Downloading == true) downloader.Cancel().GetAwaiter().GetResult();
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}
#endif
