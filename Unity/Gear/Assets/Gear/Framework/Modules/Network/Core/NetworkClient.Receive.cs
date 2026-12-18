using System;
using Cysharp.Threading.Tasks;
using Gear.Common;
using UnityEngine;

namespace Gear.Framework.Modules
{
    public sealed partial class NetworkClient
    {
        void HandleData(byte[] data)
        {
            if (closed || data == null || data.Length == 0) return;
            BytesReceived += data.Length;
            lastReceiveTime = Time.realtimeSinceStartup;
            assembler.Feed(data, OnFrame);
        }

        void OnFrame(ushort messageId, ArraySegment<byte> frame, ArraySegment<byte> payload)
        {
            if (OnRawFrame != null)
            {
                try { OnRawFrame(frame.ToArray()); }
                catch (Exception ex) { Log.Warning("[NetworkClient] OnRawFrame 回调异常: {0}", ex.Message); }
            }

            // 加密握手：会话建立前只接受 ServerHello，其余消息一律忽略
            if (handshakeEnabled && !sessionEstablished)
            {
                if (messageId == NetworkConstants.ReservedHandshakeServerHello)
                {
                    if (handshakeMasterKey == null)
                    {
                        Log.Error("[NetworkClient] 收到 ServerHello 但主密钥尚未下发（SetHandshakeMasterKey），已断开");
                        Disconnect();
                        return;
                    }
                    if (!NetworkHandshake.TryParseHello(payload, out var serverVersion, out var serverNonce, out var serverProof))
                    {
                        Log.Error("[NetworkClient] ServerHello 负载非法（期望 {0} 字节：[版本][随机数][持有证明]），已断开",
                            NetworkHandshake.HelloPayloadLength);
                        Disconnect();
                        return;
                    }
                    // 版本协商必须在证明校验之前完成：协议不兼容时说明原因即可，
                    // 不要用"持有证明校验失败"误导成密钥问题。
                    if (!NetworkProtocol.IsSupported(serverVersion))
                    {
                        Log.Error("[NetworkClient] {0}", NetworkProtocol.DescribeMismatch(serverVersion));
                        Disconnect();
                        return;
                    }
                    // 校验应答方持有主密钥：否则任何能注入一个 ServerHello 的人都能让本端
                    // 派生出一个对端并不知晓的会话密钥（连接静默失联），也谈不上"已建立加密会话"
                    var expectedServerProof = NetworkHandshake.ComputeServerProof(handshakeMasterKey, serverVersion, serverNonce);
                    if (!NetworkHandshake.ProofEquals(expectedServerProof, serverProof))
                    {
                        Log.Error("[NetworkClient] ServerHello 持有证明校验失败（对端不持有主密钥），已断开");
                        Disconnect();
                        return;
                    }
                    byte[] clientNonce = NetworkHandshake.GenerateNonce();
                    byte[] sessionKey = NetworkHandshake.DeriveSessionKey(handshakeMasterKey, serverNonce, clientNonce);
                    var clientProof = NetworkHandshake.ComputeClientProof(handshakeMasterKey, serverVersion, serverNonce, clientNonce);
                    // 先以明文发送 [ClientHello][持有证明]（服务端据此校验并完成握手），再切换本端为加密
                    if (!Send(NetworkConstants.ReservedHandshakeClientHello,
                              NetworkHandshake.BuildHello(serverVersion, clientNonce, clientProof)))
                    {
                        Log.Error("[NetworkClient] ClientHello 发送失败，已断开");
                        Disconnect();
                        return;
                    }
                    SwapToEncrypted(sessionKey);
                    return;
                }
                if (messageId == NetworkConstants.ReservedHandshakeClientHello)
                {
                    Log.Warning("[NetworkClient] 收到 ClientHello 帧（服务端不应发送），已忽略");
                    return;
                }
                // 握手未完成即收到业务/系统帧：忽略（服务端在握手完成前同样拒绝业务帧）
                return;
            }
            // 会话建立后仍收到握手帧：状态错乱防御
            if (handshakeEnabled && (messageId == NetworkConstants.ReservedHandshakeServerHello
                                     || messageId == NetworkConstants.ReservedHandshakeClientHello))
            {
                Log.Warning("[NetworkClient] 会话已建立仍收到握手帧 {0}，已忽略", messageId);
                return;
            }

            // 系统帧：PONG（服务端心跳应答）—— 仅确认链路活跃（lastReceiveTime 已在 HandleData 更新），
            // 不派发给业务层
            if (messageId == NetworkConstants.ReservedPongMessageId)
            {
                if (pingSentTime > 0f)
                {
                    LastRttMs = Mathf.Max(0f, (Time.realtimeSinceStartup - pingSentTime) * 1000f);
                    pingSentTime = -1f;
                }
                return;
            }

            // 系统帧：ACK（可靠发送确认）—— 完成对应待确认任务，不派发给业务层
            if (messageId == NetworkConstants.ReservedAckMessageId)
            {
                if (payload.Count >= 4)
                {
                    var arr = payload.Array;
                    int off = payload.Offset;
                    int seq = arr[off] | (arr[off + 1] << 8) | (arr[off + 2] << 16) | (arr[off + 3] << 24);
                    if (pendingAcks.TryGetValue(seq, out var ackTcs))
                    {
                        pendingAcks.Remove(seq);
                        ackTcs.TrySetResult(true);
                    }
                }
                return;
            }

            if (TryHandleRpcFrame(messageId, payload)) return;

            try { OnMessage?.Invoke(messageId, payload); }
            catch (Exception ex) { Log.Warning("[NetworkClient] OnMessage 回调异常: {0}", ex.Message); }
            dispatcher.Dispatch(messageId, payload);
        }

        /// <summary>切换为加密模式：发送/接收 codec 同步替换为会话密钥加密 codec，并广播会话建立事件</summary>
        void SwapToEncrypted(byte[] sessionKey)
        {
            codec = EncryptedCodec.WrapClient(NetworkCodecFactory.Create(config.codec), sessionKey);
            assembler.ReplaceCodec(codec);
            sessionEstablished = true;
            try { OnSessionEstablished?.Invoke(); }
            catch (Exception ex) { Log.Warning("[NetworkClient] OnSessionEstablished 回调异常: {0}", ex.Message); }

            // HandleConnected 里的补发发生在会话建立之前（SendDetailed 只放行 ClientHello/PING），
            // 可靠队列会在那里 break 一次；真正可发业务帧的时机是这里。不补这一次，
            // 开启 enableEncryptedHandshake + persistOnDisconnect 时断线积压的消息会永久留在队列里。
            DrainReliableResendQueue().Forget();
        }
    }
}
