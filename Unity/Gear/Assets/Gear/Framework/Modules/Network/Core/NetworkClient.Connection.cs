using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Gear.Common;
using UnityEngine;

namespace Gear.Framework.Modules
{
    public sealed partial class NetworkClient
    {
        INetworkClientChannel channel;
        ClientState state = ClientState.Disconnected;
        bool explicitStop;   // Disconnect()/Close() 置位：阻断自动重连
        bool closed;         // Close() 置位：对象终结，不可再用
        int reconnectAttempts;
        float reconnectTimer;
        bool reconnectWaiting;
        float connectingTimer;

        #region 生命周期

        /// <summary>开始连接（可重复调用：关闭旧连接后重新建立，重置重连计数）</summary>
        public void Connect()
        {
            ThrowIfClosed();
            explicitStop = false;
            reconnectAttempts = 0;
            reconnectWaiting = false;
            reconnectTimer = 0f;
            FailAllPendingAndAcks("客户端连接已重置");
            CreateChannel();
        }

        /// <summary>
        /// 主动断开：停止自动重连（可再次 Connect 复用本实例）。
        /// 在途 RPC/可靠发送必须当场失败：CloseChannel 会先解绑 OnDisconnected，
        /// 否则等待方只能各自等到超时，表现为"主动断开后调用方仍卡住"。
        /// </summary>
        public void Disconnect()
        {
            if (closed) return;
            explicitStop = true;
            reconnectWaiting = false;
            CloseChannel();
            FailAllPendingAndAcks("客户端已主动断开");
            SetState(ClientState.Disconnected);
        }

        /// <summary>彻底关闭：释放资源，此后不可再用（请重建 NetworkClient 实例）</summary>
        public void Close()
        {
            if (closed) return;
            closed = true;
            explicitStop = true;
            reconnectWaiting = false;
            CloseChannel();
            FailAllPendingAndAcks("客户端已关闭");
            SetState(ClientState.Closed);
        }

        void CreateChannel()
        {
            CloseChannel();
            if (closed) return;

            // 连接重建：上一条连接可能留下未消费的半帧（长度前缀 / RawTcp 尤其明显）。
            // 不清理会让旧连接的残余字节与新流首字节拼帧，表现为错帧或静默丢消息。
            // 这一步必须在创建新通道之前做，且与是否启用加密握手无关。
            assembler.Reset();

            // 加密握手：重连/重连后回退明文 codec 并复位会话状态（新连接需重新握手）
            if (handshakeEnabled)
            {
                codec = NetworkCodecFactory.Create(config.codec);
                assembler.ReplaceCodec(codec);
                sessionEstablished = false;
            }

            channel = NetworkChannelFactory.CreateClient(config.transport, config.channelName);
            channel.OnConnected += HandleConnected;
            channel.OnDataReceived += HandleData;
            channel.OnDisconnected += HandleDisconnected;
            channel.OnError += HandleError;
            RegisterToNetworkMgr(channel);

            connectingTimer = 0f;
            handshakeTimer = 0f;
            // 新通道：上一条连接发出的 PING 的计时不再有效，否则首条 PONG 会算出跨会话 RTT
            pingSentTime = -1f;
            SetState(ClientState.Connecting);
            try
            {
                channel.Connect(config.host, config.port);
            }
            catch (Exception ex)
            {
                Log.Warning("[NetworkClient] 发起连接异常: {0}", ex.Message);
                HandleError("发起连接异常: " + ex.Message);
                CloseChannel();
                HandleDisconnected();
            }
        }

        void CloseChannel()
        {
            var old = channel;
            channel = null;
            if (old == null) return;
            old.OnConnected -= HandleConnected;
            old.OnDataReceived -= HandleData;
            old.OnDisconnected -= HandleDisconnected;
            old.OnError -= HandleError;
            try { old.Close(); } catch (Exception ex) { Log.Warning("[NetworkClient] 关闭通道异常: {0}", ex.Message); }
            UnregisterFromNetworkMgr(old);
        }
        #endregion

        void HandleConnected()
        {
            if (closed || channel == null) return;
            reconnectAttempts = 0;
            reconnectWaiting = false;
            lastReceiveTime = Time.realtimeSinceStartup;
            heartbeatSendTimer = 0f;
            handshakeTimer = 0f;
            SetState(ClientState.Connected);
            try { OnConnected?.Invoke(); } catch (Exception ex) { Log.Warning("[NetworkClient] OnConnected 回调异常: {0}", ex.Message); }
            // 重连成功：补发断线期间积压的可靠消息（persistOnDisconnect 队列）
            DrainReliableResendQueue().Forget();
        }

        void HandleDisconnected()
        {
            if (closed) return;
            FailAllPendingAndAcks("连接已断开");
            SetState(ClientState.Disconnected);
            try { OnDisconnected?.Invoke(); } catch (Exception ex) { Log.Warning("[NetworkClient] OnDisconnected 回调异常: {0}", ex.Message); }
            if (config.autoReconnect && !explicitStop)
            {
                BeginReconnect();
            }
        }

        /// <summary>
        /// 结束全部在途请求与可靠发送等待（断线/主动断开/关闭共用）。
        /// 必须先快照并清空再完成：UniTaskCompletionSource 的续体是同步执行的，
        /// 等待方恢复后会执行 finally 里的 Remove，边遍历边完成会抛 Collection was modified，
        /// 导致断线通知、状态切换与自动重连全部被跳过。
        /// </summary>
        void FailAllPendingAndAcks(string message)
        {
            FailAllPending(message);
            if (pendingAcks.Count == 0) return;

            var acks = new List<KeyValuePair<int, UniTaskCompletionSource<bool>>>(pendingAcks);
            pendingAcks.Clear();
            for (int i = 0; i < acks.Count; i++)
            {
                acks[i].Value.TrySetResult(false);
            }
        }

        void HandleError(string error)
        {
            if (closed) return;
            Log.Warning("[NetworkClient] {0}", error);
            ReportError(error);
        }

        void BeginReconnect()
        {
            if (closed || explicitStop || !config.autoReconnect) return;
            if (config.maxReconnectAttempts >= 0 && reconnectAttempts >= config.maxReconnectAttempts)
            {
                Log.Warning("[NetworkClient] 自动重连次数耗尽（{0} 次），停止重连", reconnectAttempts);
                ReportError($"自动重连次数耗尽（{reconnectAttempts} 次），已停止");
                return; // 保持 Disconnected 状态
            }
            reconnectAttempts++;
            float delay = ComputeReconnectDelay();
            reconnectTimer = delay;
            reconnectWaiting = true;
            SetState(ClientState.Reconnecting);
            Log.Info("[NetworkClient] 将在 {0:0.0}s 后进行第 {1} 次重连", delay, reconnectAttempts);
        }

        float ComputeReconnectDelay()
        {
            float factor = Mathf.Pow(config.reconnectBackoffFactor, Mathf.Clamp(reconnectAttempts - 1, 0, 20));
            float delay = Mathf.Min(config.reconnectBaseDelay * factor, config.reconnectMaxDelay);
            if (config.reconnectJitter > 0f)
            {
                delay *= 1f - config.reconnectJitter + UnityEngine.Random.value * config.reconnectJitter * 2f;
            }
            return Mathf.Max(0.05f, delay);
        }

        #region NetworkMgr 联动

        static void RegisterToNetworkMgr(INetworkChannel channel)
        {
            try
            {
                if (NetworkMgr.IsInitialized)
                {
                    NetworkMgr.Instance.AddChannel(channel);
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[NetworkClient] NetworkMgr 注册失败: {0}", ex.Message);
            }
        }

        static void UnregisterFromNetworkMgr(INetworkChannel channel)
        {
            try
            {
                if (NetworkMgr.IsInitialized)
                {
                    NetworkMgr.Instance.ScheduleRemove(channel);
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[NetworkClient] NetworkMgr 注销失败: {0}", ex.Message);
            }
        }
        #endregion

        void ReportError(string error)
        {
            try { OnError?.Invoke(error); }
            catch (Exception ex) { Log.Warning("[NetworkClient] OnError 回调异常: {0}", ex.Message); }
        }

        void SetState(ClientState next)
        {
            if (state == next) return;
            var prev = state;
            state = next;
            try { OnStateChanged?.Invoke(prev, next); }
            catch (Exception ex) { Log.Warning("[NetworkClient] OnStateChanged 回调异常: {0}", ex.Message); }
        }

        void ThrowIfClosed()
        {
            if (closed) throw new InvalidOperationException("NetworkClient 已 Close，不可复用，请创建新实例");
        }
    }
}
