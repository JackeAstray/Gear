using System;
using System.Collections.Generic;
using System.IO;
using Gear.Common;

namespace Gear.Framework.Modules.Download
{
    public partial class UWRExecutor
    {
        private long GetResumeOffset()
        {
            string path = DownloadResultPath;
            if (!File.Exists(path)) return 0;

            long size = new FileInfo(path).Length;
            if (size > expectedSize || (size > 0 && !string.IsNullOrEmpty(fileETag) &&
                !string.Equals(ReadLocalEtag(), fileETag, StringComparison.Ordinal)))
            {
                Log.Warning("[UWRExecutor] 本地分块大小或续传标识已失效，重新下载: {0}", path);
                DeletePartialFile();
                if (File.Exists(path))
                    throw new IOException($"无法移除失效的下载分块: {path}");
                return 0;
            }
            return size;
        }

        private void PrepareRangeHeaders(long offset, long remaining)
        {
            if (chunkSize <= 0) throw new InvalidOperationException("分块大小必须大于零");
            long size = Math.Min((long)chunkSize, remaining);
            WriteLocalEtag();

            RequestHeaders ??= new Dictionary<string, string>();
            RequestHeaders["Range"] = $"bytes={offset}-{offset + size - 1}";
            RequestHeaders.Remove("If-Range");
            if (!string.IsNullOrEmpty(fileETag)) RequestHeaders["If-Range"] = fileETag;
        }
    }
}
