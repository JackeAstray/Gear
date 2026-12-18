using System;
using Cysharp.Threading.Tasks;
using Gear.Common;
using Gear.Utilities;

namespace Gear.Framework.Modules.Download
{
    public partial class FileDownloader
    {
        internal async UniTask DispatchCompletion()
        {
            bool invokeSuccess = false;
            await Locker.LockAsync(async () =>
            {
                if (!Downloading)
                {
                    return;
                }

                // 该 URI 未启动下载（Download 返回 null），视为已处理
                numFilesRemaining = Math.Max(0, numFilesRemaining - 1);
                // pendingUris 数组永不收缩，必须用 offset 判断是否还有待分发任务
                if (pendingOffset < pendingUris.Length)
                {
                    await Dispatch();
                    // Dispatch 可能因尾部全是取消标记/执行器耗尽而直接返回 false，
                    // 此时若所有在途请求也已结束，必须补一次完成判定，
                    // 否则 OnDownloadsSuccess 永不触发、Download() 拖到超时强杀。
                    if (pendingOffset >= pendingUris.Length && NumThreads == 0)
                    {
                        invokeSuccess = true;
                        endTime = Environment.TickCount;
                        downloading = false;
                    }
                }
                else if (NumThreads == 0)
                {
                    invokeSuccess = true;
                    endTime = Environment.TickCount;
                    downloading = false;
                }
            });

            // 用户回调移出锁外：避免锁内执行用户代码导致的重入死锁（SemaphoreSlim 非可重入）
            if (invokeSuccess)
            {
                OnDownloadsSuccess?.Invoke();
            }
        }

        internal async UniTask DispatchCompletion(IDownloadExecutor idf)
        {
            bool invokeSuccess = false;
            await Locker.LockAsync(async () =>
            {
                if (!Downloading)
                {
                    idf.Cancel();
                    return;
                }

                if (idf.IsCanceled)
                {
                    // Abort 会触发在途 operation 回调并递减 NumThreads。只有这一步之后才能
                    // 用释放出的并发槽派发队尾任务，避免等待死掉且不超出 MaxConcurrency。
                    if (pendingOffset < pendingUris.Length)
                    {
                        _ = Dispatch();
                    }
                    if (pendingOffset >= pendingUris.Length && NumThreads == 0 && numFilesRemaining == 0)
                    {
                        endTime = Environment.TickCount;
                        downloading = false;
                    }
                    return;
                }

                if (idf.DidError)
                {
                    didError = true;
                    if (!ContinueAfterFailure)
                    {
                        numFilesRemaining = Math.Max(0, numFilesRemaining - 1);
                        await Cancel();
                        return;
                    }
                }
                else if (!idf.CompletedMultipartDownload && idf.MultipartDownload)
                {
                    _ = Dispatch(idf);
                    return;
                }

                numFilesRemaining = Math.Max(0, numFilesRemaining - 1);
                if (pendingOffset < pendingUris.Length)
                {
                    _ = Dispatch();
                }

                // Dispatch may skip the entire remaining queue when its entries were canceled.
                if (pendingOffset >= pendingUris.Length && NumThreads == 0 && numFilesRemaining == 0)
                {
                    endTime = Environment.TickCount;
                    downloading = false;
                    invokeSuccess = !didCancel;
                }
            });

            // 用户回调移出锁外（同上：避免锁内执行用户代码）
            if (invokeSuccess)
            {
                OnDownloadsSuccess?.Invoke();
            }
        }

    }
}
