using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Gear.Common;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Gear.EditorTools.Addressables
{
    public static partial class AddressablesCdnUploader
    {
        private sealed class UploadState
        {
            [JsonProperty("files")]
            public Dictionary<string, string> Files { get; set; }
        }

        private static Dictionary<string, string> LoadUploadState()
        {
            try
            {
                return ReadUploadState(UploadStatePath);
            }
            catch (Exception ex)
            {
                Log.Warning($"[OSSUpload] 读取上传状态失败（忽略，将全量对比）: {ex.Message}", channel: LogChannel.Resource);
                return new Dictionary<string, string>();
            }
        }

        private static void SaveUploadState(Dictionary<string, string> state)
        {
            try
            {
                WriteUploadState(UploadStatePath, state);
            }
            catch (Exception ex)
            {
                Log.Warning($"[OSSUpload] 写入上传状态失败: {ex.Message}", channel: LogChannel.Resource);
            }
        }

        internal static List<string> CollectUploadFiles(params string[] folders)
        {
            var files = new List<string>();
            foreach (string folder in folders)
            {
                if (!Directory.Exists(folder)) continue;
                files.AddRange(Directory.GetFiles(folder, "*.bundle", SearchOption.AllDirectories));
                AddCatalogFiles(files, folder);
            }
            return files;
        }

        internal static bool ValidateManifestArtifacts(JObject manifest, string prefix,
            Dictionary<string, (string Path, string Hash)> artifacts, out string error)
        {
            error = null;
            if (!manifest.TryGetValue("uploadArtifacts", out JToken token)) return true;
            if (!(token is JObject expected))
            {
                error = "构建清单的 uploadArtifacts 格式无效。请重新构建 Content。";
                return false;
            }

            foreach (var entry in expected.Properties())
            {
                if (!artifacts.TryGetValue(prefix + entry.Name, out var artifact) ||
                    entry.Value.Type != JTokenType.String ||
                    !string.Equals((string)entry.Value, artifact.Hash, StringComparison.OrdinalIgnoreCase))
                {
                    error = $"产物缺失或已变更: {entry.Name}。请重新构建 Content。";
                    return false;
                }
            }

            if (expected.Count == artifacts.Count) return true;
            foreach (string key in artifacts.Keys)
            {
                if (expected.Property(key.Substring(prefix.Length)) != null) continue;
                error = $"存在清单外产物: {key}。请清理输出目录并重新构建 Content。";
                return false;
            }
            throw new InvalidOperationException("产物清单计数不一致。");
        }

        internal static bool TryPlanUpload(IEnumerable<string> paths, string keyPrefix,
            out Dictionary<string, (string Path, string Hash)> artifacts, out string error)
        {
            artifacts = new Dictionary<string, (string Path, string Hash)>(StringComparer.Ordinal);
            error = null;
            foreach (string path in paths)
            {
                string key = keyPrefix + Path.GetFileName(path);
                string hash = Md5File(path);
                if (!artifacts.TryGetValue(key, out var previous))
                {
                    artifacts.Add(key, (path, hash));
                    continue;
                }
                if (previous.Hash == hash) continue;
                error = $"上传产物冲突：{key} 对应不同内容（{previous.Path} 与 {path}）。";
                artifacts.Clear();
                return false;
            }
            return true;
        }

        internal static string GetUploadStatePrefix(Uri endpoint, string bucket) =>
            $"{endpoint.Host.ToLowerInvariant()}/{NormalizeBucketName(bucket).ToLowerInvariant()}/";

        internal static List<KeyValuePair<string, (string Path, string Hash)>> SelectPendingUploads(
            Dictionary<string, (string Path, string Hash)> artifacts, string statePrefix,
            Dictionary<string, string> state)
        {
            var pending = new List<KeyValuePair<string, (string Path, string Hash)>>();
            foreach (var artifact in artifacts)
            {
                if (!state.TryGetValue(statePrefix + artifact.Key, out string savedHash) ||
                    !string.Equals(savedHash, artifact.Value.Hash, StringComparison.OrdinalIgnoreCase))
                    pending.Add(artifact);
            }
            return pending;
        }

        internal static int UploadPending(List<KeyValuePair<string, (string Path, string Hash)>> pending,
            string statePrefix, Dictionary<string, string> state, Func<string, byte[], string> put,
            List<string> errors, Action<string, int> progress = null)
        {
            int successes = 0;
            for (int i = 0; i < pending.Count; i++)
            {
                var artifact = pending[i];
                progress?.Invoke(artifact.Key, i);
                string error;
                try
                {
                    byte[] data = File.ReadAllBytes(artifact.Value.Path);
                    using var md5 = System.Security.Cryptography.MD5.Create();
                    string hash = BitConverter.ToString(md5.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
                    error = hash == artifact.Value.Hash
                        ? put(artifact.Key, data)
                        : "文件已在上传前变更，请重新生成上传计划。";
                }
                catch (IOException ex)
                {
                    error = ex.Message;
                }
                catch (UnauthorizedAccessException ex)
                {
                    error = ex.Message;
                }
                if (error != null)
                {
                    errors.Add($"{artifact.Key}: {error}");
                    continue;
                }
                state[statePrefix + artifact.Key] = artifact.Value.Hash;
                successes++;
            }
            return successes;
        }

        internal static Dictionary<string, string> ReadUploadState(string path)
        {
            if (!File.Exists(path)) return new Dictionary<string, string>();
            var state = JsonConvert.DeserializeObject<UploadState>(File.ReadAllText(path));
            return state?.Files ?? new Dictionary<string, string>();
        }

        internal static void WriteUploadState(string path, Dictionary<string, string> files)
        {
            path = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                string json = JsonConvert.SerializeObject(new UploadState { Files = files }, Formatting.Indented);
                File.WriteAllText(temporaryPath, json, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temporaryPath, path, null);
                else File.Move(temporaryPath, path);
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
        }
    }
}
