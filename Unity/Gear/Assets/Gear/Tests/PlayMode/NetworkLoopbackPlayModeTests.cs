using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;
using Gear.Framework.Modules;

namespace Gear.Tests.PlayMode
{
    /// <summary>
    /// 真实 TCP 回环：覆盖 RPC 成功往返与"未注册处理器 → NetworkRpcException"。
    /// 不启动 GameEngine，直接驱动 NetworkServer/NetworkClient 的 Tick。
    /// </summary>
    public class NetworkLoopbackPlayModeTests
    {
        private NetworkServer server;
        private NetworkClient client;
        private int port;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            server = null;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                port = 17890 + attempt;
                var candidate = new NetworkServer(new NetworkServerConfig
                {
                    transport = NetworkTransportType.Tcp,
                    port = port,
                    codec = NetworkCodecType.MessageId,
                });
                if (candidate.Start())
                {
                    server = candidate;
                    break;
                }
                candidate.Stop();
            }
            Assert.IsNotNull(server, "无法在 17890-17894 启动 TCP 服务端");

            client = new NetworkClient(new NetworkClientConfig
            {
                transport = NetworkTransportType.Tcp,
                host = "127.0.0.1",
                port = port,
                codec = NetworkCodecType.MessageId,
                autoReconnect = true,
                reconnectBaseDelay = 0.1f,
                reconnectMaxDelay = 0.5f,
                maxReconnectAttempts = -1,
                connectTimeout = 5f,
            });
            client.Connect();

            float deadline = UnityEngine.Time.realtimeSinceStartup + 5f;
            while (!client.IsConnected)
            {
                if (UnityEngine.Time.realtimeSinceStartup > deadline)
                {
                    Assert.Fail("TCP 回环连接超时");
                }
                server.Tick();
                client.Tick();
                yield return null;
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            client?.Close();
            server?.Stop();
            client = null;
            server = null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Rpc_RoundTrip_OverRawTcpLoopback() => VerifyTransportRpc(NetworkTransportType.RawTcp);

        [UnityTest]
        public IEnumerator Rpc_RoundTrip_OverKcpLoopback() => VerifyTransportRpc(NetworkTransportType.Kcp);

        [UnityTest]
        public IEnumerator Rpc_RoundTrip_OverWebSocketLoopback() => VerifyTransportRpc(NetworkTransportType.WebSocket);

        private static IEnumerator VerifyTransportRpc(NetworkTransportType transport)
        {
            int loopbackPort;
            if (transport == NetworkTransportType.Kcp)
            {
                using var socket = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
                loopbackPort = ((System.Net.IPEndPoint)socket.Client.LocalEndPoint).Port;
            }
            else
            {
                var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                listener.Start();
                try { loopbackPort = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port; }
                finally { listener.Stop(); }
            }

            // RawTcp is a byte stream and needs explicit framing on both peers.
            var codec = transport == NetworkTransportType.RawTcp
                ? NetworkCodecType.LengthPrefixedWithId
                : NetworkCodecType.MessageId;
            var endpoint = new NetworkServer(new NetworkServerConfig
            {
                transport = transport,
                port = loopbackPort,
                codec = codec,
            });
            NetworkClient peer = null;
            try
            {
                Assert.IsTrue(endpoint.Start(), $"{transport} loopback server failed to start");
                endpoint.RegisterRequestHandler(10, (_, payload) => new[] { payload[0], (byte)2 });
                peer = new NetworkClient(new NetworkClientConfig
                {
                    transport = transport,
                    host = "127.0.0.1",
                    port = loopbackPort,
                    codec = codec,
                    autoReconnect = false,
                    connectTimeout = 5f,
                });
                peer.Connect();
                float deadline = UnityEngine.Time.realtimeSinceStartup + 5f;
                while (!peer.IsConnected && UnityEngine.Time.realtimeSinceStartup < deadline)
                {
                    endpoint.Tick();
                    peer.Tick();
                    yield return null;
                }
                Assert.IsTrue(peer.IsConnected, $"{transport} loopback connection timed out");

                var reply = peer.RequestAsync(10, new byte[] { 1 }, TimeSpan.FromSeconds(3));
                deadline = UnityEngine.Time.realtimeSinceStartup + 5f;
                while (!reply.GetAwaiter().IsCompleted && UnityEngine.Time.realtimeSinceStartup < deadline)
                {
                    endpoint.Tick();
                    peer.Tick();
                    yield return null;
                }
                Assert.IsTrue(reply.GetAwaiter().IsCompleted, $"{transport} RPC did not complete");
                CollectionAssert.AreEqual(new byte[] { 1, 2 }, reply.GetAwaiter().GetResult());
            }
            finally
            {
                peer?.Close();
                endpoint.Stop();
            }
        }

        [UnityTest]
        public IEnumerator Client_ThrowingOnErrorSubscriber_DoesNotInterruptConnectionTimeout()
        {
            var timedClient = new NetworkClient(new NetworkClientConfig
            {
                channelName = "NET_CLIENT_TIMEOUT_TEST",
                transport = NetworkTransportType.Tcp,
                host = "127.0.0.1",
                port = 0,
                codec = NetworkCodecType.MessageId,
                autoReconnect = false,
                connectTimeout = 0.01f,
            });
            timedClient.OnError += _ => throw new InvalidOperationException("listener failure");
            timedClient.Connect();

            Assert.DoesNotThrow(() => timedClient.Tick(1f));
            Assert.AreEqual(NetworkClient.ClientState.Disconnected, timedClient.State);
            Assert.IsNull(timedClient.Channel);
            timedClient.Close();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Server_StopIsSafeWhenDisconnectHandlerReenters()
        {
            int disconnected = 0;
            int stopped = 0;
            bool reentered = false;
            server.OnClientDisconnected += _ =>
            {
                disconnected++;
                if (reentered) return;
                reentered = true;
                server.Stop();
            };
            server.OnStopped += () => stopped++;

            server.Stop();

            Assert.AreEqual(1, disconnected);
            Assert.AreEqual(1, stopped);
            Assert.IsFalse(server.Started);
            Assert.AreEqual(0, server.ClientCount);
            Assert.IsFalse(server.DisconnectClient(1));
            Assert.IsNull(server.GetConnectionAddress(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator Rpc_RoundTrip_OverTcpLoopback()
        {
            server.RegisterRequestHandler(10, (connectionId, payload) =>
                new byte[] { payload[0], 2 });

            var task = client.RequestAsync(10, new byte[] { 1 }, TimeSpan.FromSeconds(3));
            while (!task.GetAwaiter().IsCompleted)
            {
                server.Tick();
                client.Tick();
                yield return null;
            }

            byte[] response = task.GetAwaiter().GetResult();
            CollectionAssert.AreEqual(new byte[] { 1, 2 }, response);
        }

        [UnityTest]
        public IEnumerator Rpc_UnregisteredHandler_ThrowsNetworkRpcException()
        {
            var task = client.RequestAsync(99, Array.Empty<byte>(), TimeSpan.FromSeconds(3));
            while (!task.GetAwaiter().IsCompleted)
            {
                server.Tick();
                client.Tick();
                yield return null;
            }

            bool threw = false;
            try
            {
                task.GetAwaiter().GetResult();
            }
            catch (NetworkRpcException ex)
            {
                threw = true;
                Assert.AreEqual(NetworkRpcFrames.ErrorCodeHandlerMissing, ex.Code);
            }

            Assert.IsTrue(threw, "未注册处理器应抛 NetworkRpcException，而不是空成功/超时");
        }

        [UnityTest]
        public IEnumerator Rpc_PreCanceledRequest_DoesNotReachServerHandler()
        {
            int handlerCalls = 0;
            server.RegisterRequestHandler(12, (connectionId, payload) =>
            {
                handlerCalls++;
                return Array.Empty<byte>();
            });

            using (var cancellation = new System.Threading.CancellationTokenSource())
            {
                cancellation.Cancel();
                var task = client.RequestAsync(12, Array.Empty<byte>(), TimeSpan.FromSeconds(3), cancellation.Token);
                Assert.IsTrue(task.GetAwaiter().IsCompleted);
                Assert.Throws<OperationCanceledException>(() => task.GetAwaiter().GetResult());
            }

            // TCP 有序交付：正常请求收到响应后，先前误发的请求必已到达。
            server.RegisterRequestHandler(13, (connectionId, payload) => new byte[] { 7 });
            var probe = client.RequestAsync(13, Array.Empty<byte>(), TimeSpan.FromSeconds(3));
            while (!probe.GetAwaiter().IsCompleted)
            {
                server.Tick();
                client.Tick();
                yield return null;
            }
            CollectionAssert.AreEqual(new byte[] { 7 }, probe.GetAwaiter().GetResult());
            Assert.AreEqual(0, handlerCalls, "预取消的请求不得发送到服务端");
        }
        [UnityTest]
        public IEnumerator Rpc_NegativeTimeout_IsRejectedBeforeRequestIsSent()
        {
            int handlerCalls = 0;
            server.RegisterRequestHandler(14, (connectionId, payload) =>
            {
                handlerCalls++;
                return Array.Empty<byte>();
            });

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                client.RequestAsync(14, Array.Empty<byte>(), TimeSpan.FromMilliseconds(-1)).GetAwaiter().GetResult());

            server.RegisterRequestHandler(13, (connectionId, payload) => new byte[] { 7 });
            var probe = client.RequestAsync(13, Array.Empty<byte>(), TimeSpan.FromSeconds(3));
            while (!probe.GetAwaiter().IsCompleted)
            {
                server.Tick();
                client.Tick();
                yield return null;
            }
            CollectionAssert.AreEqual(new byte[] { 7 }, probe.GetAwaiter().GetResult());
            Assert.AreEqual(0, handlerCalls);
        }

        [UnityTest]
        public IEnumerator Rpc_ConnectReplacementFailsPendingRequestImmediately()
        {
            server.RegisterRequestHandler(15, (connectionId, payload) => Array.Empty<byte>());
            var pending = client.RequestAsync(15, Array.Empty<byte>(), TimeSpan.FromSeconds(10));
            Assert.IsFalse(pending.GetAwaiter().IsCompleted);

            client.Connect();

            Assert.IsTrue(pending.GetAwaiter().IsCompleted);
            Assert.Throws<InvalidOperationException>(() => pending.GetAwaiter().GetResult());

            yield return null;
        }

        [UnityTest]
        public IEnumerator AutoReconnect_AfterServerRestart_AndRpcWorks()
        {
            // 停服务端：客户端应进入 Disconnected/Reconnecting
            server.Stop();
            float deadline = UnityEngine.Time.realtimeSinceStartup + 5f;
            while (client.IsConnected && UnityEngine.Time.realtimeSinceStartup < deadline)
            {
                client.Tick();
                yield return null;
            }
            Assert.IsFalse(client.IsConnected, "服务端停止后客户端应断开");

            // 同一端口重启服务端，客户端应自动重连
            var restarted = new NetworkServer(new NetworkServerConfig
            {
                transport = NetworkTransportType.Tcp,
                port = port,
                codec = NetworkCodecType.MessageId,
            });
            Assert.IsTrue(restarted.Start(), "重启 TCP 服务端失败");
            server = restarted;

            deadline = UnityEngine.Time.realtimeSinceStartup + 8f;
            while (!client.IsConnected && UnityEngine.Time.realtimeSinceStartup < deadline)
            {
                server.Tick();
                client.Tick();
                yield return null;
            }
            Assert.IsTrue(client.IsConnected, "客户端应自动重连成功");

            // 重连后 RPC 仍可用（覆盖 CreateChannel 重置分帧缓冲）
            server.RegisterRequestHandler(11, (connectionId, payload) => new byte[] { 7 });
            var task = client.RequestAsync(11, Array.Empty<byte>(), TimeSpan.FromSeconds(3));
            while (!task.GetAwaiter().IsCompleted)
            {
                server.Tick();
                client.Tick();
                yield return null;
            }
            CollectionAssert.AreEqual(new byte[] { 7 }, task.GetAwaiter().GetResult());
        }
    }
}
