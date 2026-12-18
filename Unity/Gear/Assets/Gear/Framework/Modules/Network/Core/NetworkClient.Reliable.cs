using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Gear.Common;
using UnityEngine;

namespace Gear.Framework.Modules
{
    public sealed partial class NetworkClient
    {
        // 可靠发送待确认表（seq → 确认信号；SendReliableAsync 使用）
        readonly Dictionary<int, UniTaskCompletionSource<bool>> pendingAcks = new Dictionary<int, UniTaskCompletionSource<bool>>();

        int reliableSeq; // 可靠发送序号（Interlocked 自增）

        // ===== 断线可靠消息重发队列（SendReliableAsync persistOnDisconnect=true 时使用）=====
        private readonly Queue<(ushort messageId, byte[] payload)> reliableResendQueue
            = new Queue<(ushort messageId, byte[] payload)>();
        private const int MaxReliableResendQueue = 256;

        /// <summary>
        /// 服务端解包后回 ACK，超时自动重发。返回 true 表示收到 ACK，业务仍需自行保证幂等。
        /// persistOnDisconnect=true 时，断线/重试耗尽会把消息放入重发队列，重连成功后自动补发。
        /// </summary>
        public async UniTask<bool> SendReliableAsync(ushort messageId, byte[] payload, TimeSpan timeout, int maxRetries = 5, bool persistOnDisconnect = false)
        {
            if (persistOnDisconnect) payload = ReliablePayload.Snapshot(payload);
            if (!IsConnected)
            {
                if (persistOnDisconnect) TryEnqueueReliable(messageId, payload);
                return false;
            }

            int seq = Interlocked.Increment(ref reliableSeq);
            // 回绕后跳过仍在等待 ACK 的序号，避免覆盖 pendingAcks 中的前一个 tcs
            while (pendingAcks.ContainsKey(seq))
            {
                seq = Interlocked.Increment(ref reliableSeq);
            }
            byte[] framePayload = BuildReliablePayload(seq, messageId, payload);
            var tcs = new UniTaskCompletionSource<bool>();
            pendingAcks[seq] = tcs;

            try
            {
                for (int attempt = 0; attempt <= maxRetries; attempt++)
                {
                    if (!IsConnected || !Send(NetworkConstants.ReservedAckMessageId, framePayload))
                    {
                        if (persistOnDisconnect) TryEnqueueReliable(messageId, payload);
                        return false;
                    }

                    // 必须用不抛异常的 TimeoutWithoutException：Timeout<T> 超时会抛 TimeoutException，
                    // 重试循环永远走不到；且超时计时用 UnscaledDeltaTime，游戏暂停时不悬挂。
                    // tcs 完成值：true=收到 ACK；false=连接断开（HandleDisconnected 置 false），
                    // 此路径不可误报成功（支付/存档类消息从未送达）。
                    var (isTimeout, ackResult) = await tcs.Task.TimeoutWithoutException(timeout, DelayType.UnscaledDeltaTime);
                    if (isTimeout) continue; // 超时：重发
                    if (!ackResult && persistOnDisconnect)
                    {
                        // 断线：消息未送达，入队待重连补发
                        TryEnqueueReliable(messageId, payload);
                    }
                    return ackResult;
                }
            }
            finally
            {
                pendingAcks.Remove(seq);
            }

            if (persistOnDisconnect) TryEnqueueReliable(messageId, payload);
            Log.Warning("[NetworkClient] 可靠发送 seq={0} 重试 {1} 次未获确认", seq, maxRetries);
            return false;
        }

        /// <summary>入队待重发的可靠消息（有界：防止断线期间无限积压）</summary>
        void TryEnqueueReliable(ushort messageId, byte[] payload)
        {
            if (reliableResendQueue.Count >= MaxReliableResendQueue)
            {
                Log.Warning("[NetworkClient] 可靠消息重发队列已满（{0}），丢弃 messageId={1}", MaxReliableResendQueue, messageId);
                return;
            }
            reliableResendQueue.Enqueue((messageId, payload));
        }

        /// <summary>重连成功后补发积压的可靠消息（persistOnDisconnect=false，避免失败自我回填成死循环）</summary>
        async UniTaskVoid DrainReliableResendQueue()
        {
            while (reliableResendQueue.Count > 0 && IsConnected && !closed)
            {
                // 先 Peek 再发送，成功后才 Dequeue：原实现先出队再发送，
                // 一旦这次发送失败（恰好又断线），这条消息就永久丢了。
                var (id, payload) = reliableResendQueue.Peek();
                Log.Debug("[NetworkClient] 重连补发可靠消息 messageId={0}（剩余 {1}）", id, reliableResendQueue.Count);
                bool sent = await SendReliableAsync(id, payload, TimeSpan.FromSeconds(Mathf.Max(1f, config.reconnectBaseDelay)), 2);
                if (!sent)
                {
                    // 仍连不上：保留队首并停止本轮，等下一次重连成功再继续；
                    // 若已连接但重试耗尽，也停下来避免死循环（消息仍在队列里，可人工重试）。
                    Log.Warning("[NetworkClient] 重连补发失败，保留消息 messageId={0}（剩余 {1}）", id, reliableResendQueue.Count);
                    break;
                }
                reliableResendQueue.Dequeue();
            }
        }

        /// <summary>打包可靠帧负载：[4B seq 小端][2B 原消息 ID 小端][原负载]</summary>
        static byte[] BuildReliablePayload(int seq, ushort messageId, byte[] payload)
        {
            if (payload == null) payload = Array.Empty<byte>();
            var result = new byte[6 + payload.Length];
            result[0] = (byte)seq;
            result[1] = (byte)(seq >> 8);
            result[2] = (byte)(seq >> 16);
            result[3] = (byte)(seq >> 24);
            result[4] = (byte)(messageId & 0xFF);
            result[5] = (byte)(messageId >> 8);
            Buffer.BlockCopy(payload, 0, result, 6, payload.Length);
            return result;
        }
    }
}
