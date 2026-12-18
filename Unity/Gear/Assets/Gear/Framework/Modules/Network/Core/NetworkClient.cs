using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

using Gear.Common;
using Gear.Utilities;
namespace Gear.Framework.Modules
{
    /// <summary>
    /// 高级网络客户端 —— 传输无关的统一客户端 API：
    /// 1. 统一 TCP / KCP / WebSocket / RawTcp 四种传输（NetworkChannelFactory）；
    /// 2. 可插拔编解码器（消息 ID / 长度前缀 / 原始透传），对接任意服务器协议；
    /// 3. 状态机 + 自动重连（指数退避 + 抖动）+ 连接超时；
    /// 4. 心跳发送 + 死链检测（heartbeatTimeout &gt; 0 时启用）；
    /// 5. 消息分发（按 ID / 强类型 / 请求响应 RPC 带超时）；
    /// 6. 线程安全：所有事件均在 Tick 调用线程（主线程）派发。
    /// 宿主需每帧调用 Tick()，或调用 DriveAsync(...).Forget() 自动驱动。
    /// </summary>
    public sealed partial class NetworkClient
    {
        /// <summary>客户端连接状态机</summary>
        public enum ClientState
        {
            /// <summary>空闲未连接</summary>
            Disconnected = 0,
            /// <summary>正在建立连接</summary>
            Connecting = 1,
            /// <summary>已连接</summary>
            Connected = 2,
            /// <summary>等待重连（倒计时中）</summary>
            Reconnecting = 3,
            /// <summary>已关闭（Close 后不可再用）</summary>
            Closed = 4,
        }

        readonly NetworkClientConfig config;
        INetworkMessageCodec codec; // 加密握手完成后替换为加密 codec
        readonly NetworkStreamAssembler assembler;
        readonly NetworkTypedProtocol typedProtocol = new NetworkTypedProtocol();
        readonly INetworkSerializer serializer;
        readonly NetworkMessageDispatcher dispatcher = new NetworkMessageDispatcher();
        float handshakeTimer;
        float heartbeatSendTimer;
        float lastReceiveTime;

        // 加密握手（config.enableEncryptedHandshake 开启时生效）
        bool handshakeEnabled;
        byte[] handshakeMasterKey;
        bool sessionEstablished;

        // ===== 流量统计 / RTT =====
        /// <summary>累计发送字节数（协议帧，含帧头）</summary>
        public long BytesSent { get; private set; }
        /// <summary>累计接收字节数（原始字节流）</summary>
        public long BytesReceived { get; private set; }
        /// <summary>最近一次心跳往返时延（毫秒；0 = 尚无测量）</summary>
        public float LastRttMs { get; private set; }
        private float pingSentTime = -1f;

        /// <summary>状态变化（旧状态, 新状态）</summary>
        public event Action<ClientState, ClientState> OnStateChanged;
        public event Action OnConnected;
        public event Action OnDisconnected;
        /// <summary>完整帧原始字节（含帧头，副本可安全持有）</summary>
        public event Action<byte[]> OnRawFrame;
        /// <summary>解码后的消息（消息 ID + 负载段，零拷贝，回调返回后失效）</summary>
        public event Action<ushort, ArraySegment<byte>> OnMessage;
        /// <summary>加密握手完成（业务通信应等待此事件；enableEncryptedHandshake 关闭时在连接成功时即视为完成）</summary>
        public event Action OnSessionEstablished;
        public event Action<string> OnError;

        public ClientState State => state;
        public bool IsConnected => state == ClientState.Connected && channel != null && channel.IsConnect;

        /// <summary>
        /// 通道是否已丢失：只有"状态仍是 Connected、但底层通道已断开"才算。
        /// 抽成静态方法是为了让 EditMode 用例能直接覆盖这个判定（不启动真实网络）。
        /// </summary>
        public static bool IsChannelLost(ClientState state, INetworkClientChannel channel)
        {
            return state == ClientState.Connected && (channel == null || !channel.IsConnect);
        }
        /// <summary>加密会话是否已建立（enableEncryptedHandshake 关闭时连接成功即为 true）</summary>
        public bool IsSessionEstablished => !handshakeEnabled || sessionEstablished;
        public NetworkClientConfig Config => config;
        public int ReconnectAttempts => reconnectAttempts;
        public INetworkClientChannel Channel => channel;
        public INetworkMessageCodec Codec => codec;
        /// <summary>消息分发器（RegisterHandler / OnUnknownMessage）</summary>
        public NetworkMessageDispatcher Dispatcher => dispatcher;

        public NetworkClient(NetworkClientConfig config)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            if (string.IsNullOrEmpty(config.host)) throw new ArgumentException("host 不能为空", nameof(config));
            codec = NetworkCodecFactory.Create(config.codec);
            assembler = new NetworkStreamAssembler(codec, config.maxAssembledFrameSize);
            serializer = JsonNetSerializer.Instance;
            handshakeEnabled = config.enableEncryptedHandshake;
            if (handshakeEnabled && !NetworkCodecFactory.SupportsMessageIds(config.codec))
                throw new ArgumentException("加密握手需要支持消息 ID 的编解码器", nameof(config));
            if (config.enableHeartbeat && !NetworkCodecFactory.SupportsMessageIds(config.codec))
                throw new ArgumentException("协议心跳需要支持消息 ID 的编解码器", nameof(config));
            handshakeMasterKey = config.handshakeMasterKey;
            if (handshakeEnabled && (handshakeMasterKey == null || handshakeMasterKey.Length != 32))
            {
                Log.Warning("[NetworkClient] 启用加密握手但未提供 32 字节主密钥（等待 SetHandshakeMasterKey 运行时下发）");
                handshakeMasterKey = null;
            }
        }

        /// <summary>运行时下发握手主密钥（32 字节）。生产环境应通过 HTTPS 登录接口下发，替代硬编码常量</summary>
        public void SetHandshakeMasterKey(byte[] masterKey)
        {
            if (masterKey == null || masterKey.Length != 32)
            {
                Log.Error("[NetworkClient] SetHandshakeMasterKey：主密钥必须为 32 字节");
                return;
            }
            handshakeMasterKey = masterKey;
        }

        #region 驱动

        /// <summary>驱动一帧（使用 unscaledDeltaTime）</summary>
        public void Tick()
        {
            Tick(Time.unscaledDeltaTime);
        }

        /// <summary>驱动一帧（自定义时间步长）</summary>
        public void Tick(float deltaTime)
        {
            if (closed) return;

            if (reconnectWaiting)
            {
                reconnectTimer -= deltaTime;
                if (reconnectTimer <= 0f)
                {
                    reconnectWaiting = false;
                    if (!closed && !explicitStop)
                    {
                        CreateChannel();
                    }
                }
            }

            if (IsChannelLost(state, channel))
            {
                Log.Warning("[NetworkClient] 通道已断开（可能被同名通道替换），触发重连流程");
                CloseChannel();
                HandleDisconnected();
            }

            if (state == ClientState.Connecting && config.connectTimeout > 0f)
            {
                connectingTimer += deltaTime;
                if (connectingTimer >= config.connectTimeout)
                {
                    Log.Warning("[NetworkClient] 连接超时（{0}s）", config.connectTimeout);
                    ReportError($"连接超时（{config.connectTimeout}s）");
                    CloseChannel();
                    HandleDisconnected(); // 触发自动重连流程
                }
            }

            if (state == ClientState.Connected)
            {
                if (config.heartbeatTimeout > 0f
                    && Time.realtimeSinceStartup - lastReceiveTime >= config.heartbeatTimeout)
                {
                    Log.Warning("[NetworkClient] 心跳超时（{0}s 未收到数据），判定死链", config.heartbeatTimeout);
                    ReportError($"心跳超时（{config.heartbeatTimeout}s），判定死链");
                    CloseChannel();
                    HandleDisconnected();
                }
                else if (config.enableHeartbeat && config.heartbeatInterval > 0f)
                {
                    heartbeatSendTimer += deltaTime;
                    if (heartbeatSendTimer >= config.heartbeatInterval)
                    {
                        heartbeatSendTimer = 0f;
                        SendHeartbeat();
                    }
                }
            }

            if (state == ClientState.Connected && handshakeEnabled && !sessionEstablished && config.handshakeTimeout > 0f)
            {
                handshakeTimer += deltaTime;
                if (handshakeTimer >= config.handshakeTimeout)
                {
                    Log.Warning("[NetworkClient] 加密握手超时（{0}s 未完成），断开并重连", config.handshakeTimeout);
                    ReportError($"加密握手超时（{config.handshakeTimeout}s）");
                    CloseChannel();
                    HandleDisconnected();
                }
            }

            // 4) 通道刷新（事件在本帧内派发）
            channel?.TickRefresh();
        }

        /// <summary>
        /// 自动驱动（UniTask 循环，直到取消或 Close）。
        /// 用法：client.DriveAsync(ct).Forget(); 期间无需手动 Tick。
        /// </summary>
        public async UniTask DriveAsync(CancellationToken cancellationToken = default)
        {
            while (!cancellationToken.IsCancellationRequested && !closed)
            {
                Tick();
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken).SuppressCancellationThrow();
            }
        }
        #endregion

        #region 发送 / 消息注册

        /// <summary>发送负载（消息 ID = 0）</summary>
        public bool Send(byte[] payload) => Send(NetworkConstants.DefaultMessageId, payload);

        /// <summary>发送结果（背压感知：区别于 Send 只回 bool）</summary>
        public enum SendResult
        {
            /// <summary>发送成功</summary>
            Ok,
            /// <summary>未连接</summary>
            NotConnected,
            /// <summary>通道拒绝（发送缓冲满/背压）或编码/发送异常</summary>
            Rejected,
        }

        /// <summary>
        /// 发送消息并返回详细结果（背压感知）：通道层返回 false 时统一归为 Rejected，
        /// 调用方可据此降速/丢弃非关键消息，与发送侧的速率限制构成全链路背压。
        /// </summary>
        public SendResult SendDetailed(ushort messageId, byte[] payload)
        {
            if (messageId != 0 && !NetworkCodecFactory.SupportsMessageIds(config.codec))
                return SendResult.Rejected;
            if (!IsConnected)
            {
                Log.Warning("[NetworkClient] 未连接，发送失败");
                return SendResult.NotConnected;
            }
            // 加密握手：会话建立前仅允许 ClientHello 与心跳 PING（业务/RPC/可靠帧服务端尚无法解密）
            if (handshakeEnabled && !sessionEstablished)
            {
                bool allowed = messageId == NetworkConstants.ReservedHandshakeClientHello
                               || messageId == NetworkConstants.ReservedPingMessageId;
                if (!allowed)
                {
                    Log.Warning("[NetworkClient] 加密握手未完成，丢弃消息 {0}", messageId);
                    return SendResult.Rejected;
                }
            }
            byte[] frame;
            try
            {
                frame = codec.Encode(messageId, payload);
            }
            catch (Exception ex)
            {
                ReportError("编码异常: " + ex.Message);
                return SendResult.Rejected;
            }
            try
            {
                bool ok = channel.SendMessage(frame);
                if (ok) BytesSent += frame.Length;
                return ok ? SendResult.Ok : SendResult.Rejected;
            }
            catch (Exception ex)
            {
                ReportError("发送异常: " + ex.Message);
                return SendResult.Rejected;
            }
        }

        /// <summary>发送消息（消息 ID + 负载，按编解码器组装帧）</summary>
        public bool Send(ushort messageId, byte[] payload)
        {
            return SendDetailed(messageId, payload) == SendResult.Ok;
        }

        /// <summary>发送 UTF-8 文本（消息 ID = 0）</summary>
        public bool SendString(string text)
        {
            return Send(Encoding.UTF8.GetBytes(text ?? string.Empty));
        }

        /// <summary>注册类型与消息 ID 的绑定（SendObject / RegisterObjectHandler 的前置步骤）</summary>
        public void RegisterObjectMessage<T>(ushort messageId)
        {
            typedProtocol.Register<T>(messageId);
        }

        /// <summary>发送强类型对象（JSON 序列化，类型需先注册）</summary>
        public bool SendObject<T>(T obj)
        {
            if (!typedProtocol.TryGetId(typeof(T), out var messageId))
            {
                Log.Error("[NetworkClient] 类型 {0} 未注册消息 ID，请先调用 RegisterObjectMessage", typeof(T).Name);
                return false;
            }
            byte[] data;
            try
            {
                data = serializer.Serialize(obj);
            }
            catch (Exception ex)
            {
                ReportError($"对象序列化失败（{typeof(T).Name}）: " + ex.Message);
                return false;
            }
            return Send(messageId, data);
        }

        /// <summary>注册强类型消息处理器（类型需先注册消息 ID）</summary>
        public void RegisterObjectHandler<T>(Action<T> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            if (!typedProtocol.TryGetId(typeof(T), out var messageId))
            {
                throw new InvalidOperationException($"类型 {typeof(T).Name} 未注册消息 ID，请先调用 RegisterObjectMessage");
            }
            dispatcher.RegisterHandler(messageId, payload =>
            {
                try
                {
                    handler(serializer.Deserialize<T>(payload.AsMemory()));
                }
                catch (Exception ex)
                {
                    Log.Warning("[NetworkClient] 对象处理器异常（{0}）: {1}", typeof(T).Name, ex.Message);
                }
            });
        }

        #endregion

        #region 心跳

        void SendHeartbeat()
        {
            // 协议级心跳：保留 ID PING 帧（不占用业务 ID 0、不混用 heartbeatText），
            // 服务端自动回 PONG 应答；配合服务端 idleTimeoutSeconds 完成死链双向检测。
            // 记录发送时刻：PONG 回来时计算 RTT（LastRttMs 供诊断/延迟补偿使用）
            pingSentTime = Time.realtimeSinceStartup;
            if (!Send(NetworkConstants.ReservedPingMessageId, Array.Empty<byte>()))
            {
                pingSentTime = -1f;
                Log.Warning("[NetworkClient] 心跳发送失败");
            }
        }

        #endregion

    }
}
