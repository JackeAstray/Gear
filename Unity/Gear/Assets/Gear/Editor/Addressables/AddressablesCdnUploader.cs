using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Security.Cryptography;
using System.Text;
using Gear.Common;
using UnityEditor;
using UnityEngine;

namespace Gear.EditorTools.Addressables
{
    /// <summary>
    /// Addressables 构建产物自动上传 —— 阿里云 OSS（HTTP PUT + 签名，纯 C#，无第三方 SDK）。
    ///
    /// 特性：
    /// - 增量上传：基于 Build/Addressables/upload_state.json 记录上次各文件 md5，仅上传变化文件（省流量、省请求）。
    /// - 目录结构：{prefix}/{platform}/{fileName}（prefix 默认 gear/{version}，与远程部署指南 CDN 目录一致）。
    /// - 覆盖对象：remoteUploadFolder 内所有 .bundle + catalog_*.json。
    ///
    /// 配置：菜单 Gear → Addressables → OSS 上传配置…（Endpoint/Bucket/AK/SK/Prefix，存 EditorPrefs）。
    /// 上传：菜单 Gear → Addressables → 上传到 OSS（增量）
    ///
    /// 文档：Docs/Addressables/远程部署指南.md
    /// 注意：AK/SK 存于本机 EditorPrefs，请勿提交到版本库；建议使用最小权限的 RAM 子账号。
    /// </summary>
    public static partial class AddressablesCdnUploader
    {
        private const string VersionJsonPath = "Build/Addressables/version.json";
        private const string UploadStatePath = "Build/Addressables/upload_state.json";

        // EditorPrefs 键（本机持久化，不入库）
        private const string PrefEndpoint = "RM.OSS.Endpoint";
        private const string PrefBucket = "RM.OSS.Bucket";
        private const string PrefAK = "RM.OSS.AccessKey";
        private const string PrefSK = "RM.OSS.SecretKey";
        private const string PrefPrefix = "RM.OSS.Prefix";
        private const string PrefVersion = "RM.OSS.Version";

        public static string Endpoint
        {
            get => EditorPrefs.GetString(PrefEndpoint, "https://oss-cn-hangzhou.aliyuncs.com");
            set => EditorPrefs.SetString(PrefEndpoint, value);
        }
        public static string Bucket
        {
            get => EditorPrefs.GetString(PrefBucket, "");
            set => EditorPrefs.SetString(PrefBucket, value);
        }
        public static string AccessKey
        {
            get => EditorPrefs.GetString(PrefAK, "");
            set => EditorPrefs.SetString(PrefAK, value);
        }
        public static string SecretKey
        {
            get => EditorPrefs.GetString(PrefSK, "");
            set => EditorPrefs.SetString(PrefSK, value);
        }

        /// <summary>
        /// 上传所需的 Bucket/AK/SK 是否齐全。流水线用它区分"未配置（跳过，不算失败）"
        /// 与"配置了但上传失败（必须让构建/CI 失败）"。
        /// </summary>
        public static bool IsConfigured =>
            !string.IsNullOrEmpty(Bucket) && !string.IsNullOrEmpty(AccessKey) && !string.IsNullOrEmpty(SecretKey);
        /// <summary>对象前缀，支持 {version} 占位，如 gear/{version}</summary>
        public static string Prefix
        {
            get => EditorPrefs.GetString(PrefPrefix, "gear/{version}");
            set => EditorPrefs.SetString(PrefPrefix, value);
        }
        /// <summary>手动指定 version（覆盖 version.json 的 version 字段；留空则用 version.json）</summary>
        public static string VersionOverride
        {
            get => EditorPrefs.GetString(PrefVersion, "");
            set => EditorPrefs.SetString(PrefVersion, value);
        }

        // ============================================================
        //  上传入口（独立菜单触发）
        // ============================================================
        /// <summary>未安装包或未启用 Addressables 时灰掉上传菜单。</summary>
        [MenuItem("Gear/构建与发布/Addressables/上传/OSS 上传配置…", true)]
        [MenuItem("Gear/构建与发布/Addressables/上传/上传到 OSS（增量）", true)]
        private static bool UploadMenuValidate() => AddressablesSetup.CanUseAddressables;

        /// <summary>打开 OSS 上传配置窗口（Endpoint / Bucket / AK / SK / Prefix / Version）</summary>
        [MenuItem("Gear/构建与发布/Addressables/上传/OSS 上传配置…", false, 440)]
        public static void OpenConfigWindow()
        {
            OSSUploadConfigWindow.Open();
        }

        [MenuItem("Gear/构建与发布/Addressables/上传/上传到 OSS（增量）", false, 441)]
        public static void UploadToOSS()
        {
            bool ok = UploadToOSSCore(out string message);
            if (Application.isBatchMode)
            {
                if (ok) Log.Debug("[OSSUpload] " + message, channel: LogChannel.Resource);
                else Log.Error("[OSSUpload] " + message, channel: LogChannel.Resource);
                return;
            }
            EditorUtility.DisplayDialog("上传到 OSS" + (ok ? "" : "（未完成）"), message, "确定");
        }

        /// <summary>批处理安全上传入口（不弹窗）：返回是否成功与结果消息。供流水线 / CI（-executeMethod）调用。</summary>
        public static bool UploadToOSSBatch(out string message)
        {
            return UploadToOSSCore(out message);
        }

        /// <summary>上传核心逻辑（无 UI）：配置校验 → 收集文件 → 增量对比 → 上传 → 保存状态。返回是否成功。</summary>
        private static bool UploadToOSSCore(out string message)
        {
            message = null;

            string endpoint = Endpoint.Trim().TrimEnd('/');
            if (!endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !endpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                endpoint = "https://" + endpoint;
            }
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri endpointUri) ||
                string.IsNullOrEmpty(endpointUri.Host))
            {
                message = $"OSS Endpoint 无效：{Endpoint}";
                return false;
            }

            // 1. 配置校验
            if (string.IsNullOrEmpty(Bucket) || string.IsNullOrEmpty(AccessKey) || string.IsNullOrEmpty(SecretKey))
            {
                message = "尚未配置 OSS 参数（Bucket / AK / SK）。请先执行：Gear → Addressables → OSS 上传配置…";
                return false;
            }

            // 2. 读取 version.json
            if (!File.Exists(VersionJsonPath))
            {
                message = $"未找到 {VersionJsonPath}。请先执行「构建 Content」生成版本清单。";
                return false;
            }
            JObject manifest;
            try
            {
                manifest = JObject.Parse(File.ReadAllText(VersionJsonPath));
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
            {
                message = $"无法读取构建清单: {ex.Message}";
                return false;
            }

            string uploadFolder = manifest.Value<string>("remoteUploadFolder");
            string remoteCatalogFolder = manifest.Value<string>("remoteCatalogFolder");
            string platform = manifest.Value<string>("platform") ?? "";
            string buildVersion = manifest.Value<string>("version") ?? "";

            // 容错：remoteUploadFolder 可能是目录，也可能是 settings.json 文件路径（旧版 version.json），
            // 若指向文件则取其所在目录。
            if (!string.IsNullOrEmpty(uploadFolder) && !Directory.Exists(uploadFolder))
            {
                string parent = Path.GetDirectoryName(uploadFolder);
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                    uploadFolder = parent;
            }
            if (string.IsNullOrEmpty(uploadFolder) || !Directory.Exists(uploadFolder))
            {
                message = $"version.json 中 remoteUploadFolder 无效：{uploadFolder}。请确认已构建 Content。";
                return false;
            }

            string version = string.IsNullOrEmpty(VersionOverride) ? buildVersion : VersionOverride;
            string prefix = Prefix.Replace("{version}", version);
            string statePrefix = GetUploadStatePrefix(endpointUri, Bucket);

            // 旧清单缺少远端路径时，兼容 ServerData 布局。
            if (string.IsNullOrEmpty(remoteCatalogFolder) || !Directory.Exists(remoteCatalogFolder))
                remoteCatalogFolder = Path.Combine(Directory.GetCurrentDirectory(), "ServerData", platform);
            if (!Directory.Exists(remoteCatalogFolder))
            {
                message = $"远程 Addressables 输出目录不存在：{remoteCatalogFolder}";
                return false;
            }

            string keyPrefix = $"{prefix}/{platform}/";
            var files = CollectUploadFiles(uploadFolder, remoteCatalogFolder);
            if (!TryPlanUpload(files, keyPrefix, out var artifacts, out message) ||
                !ValidateManifestArtifacts(manifest, keyPrefix, artifacts, out message))
            {
                Log.Error("[OSSUpload] " + message, channel: LogChannel.Resource);
                return false;
            }
            if (artifacts.Count == 0)
            {
                message = "未找到 .bundle 或远程 catalog（catalog_*.bin/.hash），无可上传内容。";
                return false;
            }

            var state = LoadUploadState();
            var toUpload = SelectPendingUploads(artifacts, statePrefix, state);
            int skipped = artifacts.Count - toUpload.Count;


            if (toUpload.Count == 0)
            {
                message = $"增量对比完成：全部 {artifacts.Count} 个文件已是最新（跳过 {skipped} 个），无需上传。";
                // 没有任何待上传内容是"成功"而不是失败：否则流水线/CI 会把一次完全正常的
                // 幂等构建当成上传失败（菜单也会显示"未完成"）。
                return true;
            }

            // 5. 确认（仅 GUI 交互；批处理 / 流水线自动执行）
            if (!Application.isBatchMode && !EditorUtility.DisplayDialog("上传到 OSS",
                    $"将上传 {toUpload.Count} 个文件（跳过 {skipped} 个已是最新）到：\n{prefix}/{platform}/\nBucket: {Bucket}\n\n是否继续？",
                    "上传", "取消"))
            {
                message = "已取消";
                return false;
            }

            // 6. 逐个上传
            int ok = 0;
            var errors = new List<string>();
            try
            {
                ok = UploadPending(toUpload, statePrefix, state, (key, data) =>
                    PutObject(key, data, out string error) ? null : error, errors,
                    (key, index) => EditorUtility.DisplayProgressBar("上传到 OSS",
                        $"[{index + 1}/{toUpload.Count}] {key}", (float)index / toUpload.Count));
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            SaveUploadState(state);

            if (errors.Count == 0)
            {
                message = $"上传完成：{ok}/{toUpload.Count} 成功，跳过 {skipped} 个未变文件。目标 {prefix}/{platform}/";
                Log.Debug("[OSSUpload] " + message, channel: LogChannel.Resource);
                return true;
            }
            message = $"部分失败：成功 {ok}/{toUpload.Count}，失败 {errors.Count} 个：\n" + string.Join("\n", errors);
            Log.Error("[OSSUpload] " + message, channel: LogChannel.Resource);
            return false;
        }

        // ============================================================
        //  OSS PUT 上传（Header 携带签名）
        // ============================================================
        /// <summary>
        /// 规范化 Bucket 名称：若误填了完整 Endpoint（如 lla-game-asset.oss-cn-beijing.aliyuncs.com），
        /// 自动剥离 ".oss-xxx.aliyuncs.com" 后缀，只保留纯桶名（如 lla-game-asset）。
        /// </summary>
        internal static string NormalizeBucketName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            string b = raw.Trim();
            // 处理用户可能粘贴了完整 URL（带协议）
            int scheme = b.IndexOf("://", StringComparison.Ordinal);
            if (scheme >= 0) b = b.Substring(scheme + 3);
            // 处理带路径（如 bucket.oss-xxx.aliyuncs.com/... 或 /bucket）
            int slash = b.IndexOf('/');
            if (slash >= 0) b = b.Substring(0, slash);
            // 剥离 .oss-...aliyuncs.com 后缀
            int dot = b.IndexOf(".oss-", StringComparison.OrdinalIgnoreCase);
            if (dot > 0) b = b.Substring(0, dot);
            return b;
        }

        /// <summary>上传单个文件到 OSS，返回是否成功</summary>
        private static bool PutObject(string objectKey, byte[] data, out string error)
        {
            error = null;
            try
            {
                // OSS 为 HTTPS，确保使用 TLS 1.2
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

                string bucket = NormalizeBucketName(Bucket);
                if (string.IsNullOrEmpty(bucket))
                {
                    error = "Bucket 名称为空，请先在「OSS 上传配置…」填写。";
                    return false;
                }

                DateTime utcNow = DateTime.UtcNow;
                string date = utcNow.ToString("ddd, dd MMM yyyy HH:mm:ss 'GMT'",
                    System.Globalization.CultureInfo.InvariantCulture);
                string contentType = objectKey.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                    ? "application/json"
                    : "application/octet-stream";
                string canonicalResource = $"/{bucket}/{objectKey}";

                // OSS Header 签名规则（StringToSign）：
                //   VERB\n Content-MD5\n Content-Type\n Date\n CanonicalizedOSSHeaders\n CanonicalizedResource
                // 注意：x-oss-* 自定义头必须小写并按字母序参与签名，且须与请求头完全一致。
                // 不设置对象 ACL：阿里云默认禁止 Put public object acl（AccessDenied），
                // 对象公共可读改为依赖 Bucket 级权限（OSS 控制台把 Bucket 设为公共读即可）。
                string stringToSign = $"PUT\n\n{contentType}\n{date}\n{canonicalResource}";

                using (var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(SecretKey)))
                {
                    byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(stringToSign));
                    string signature = Convert.ToBase64String(hash);
                    string authorization = $"OSS {AccessKey}:{signature}";

                    // Endpoint 允许不带协议填写（如 oss-cn-beijing.aliyuncs.com），自动补 https://
                    string endpoint = Endpoint.Trim().TrimEnd('/');
                    if (!endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                        !endpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        endpoint = "https://" + endpoint;
                    }
                    var endpointUri = new Uri(endpoint);

                    // 阿里云 OSS 强制要求 virtual-hosted style（三级域名）访问：
                    //   https://{bucket}.oss-cn-beijing.aliyuncs.com/{object}
                    // 不允许 path-style（https://oss-cn-beijing.aliyuncs.com/{bucket}/{object}）
                    // （否则返回 403 SecondLevelDomainForbidden）
                    string url = $"https://{bucket}.{endpointUri.Host}/{objectKey}";
                    Log.Debug($"[OSSUpload] PUT -> {url}", channel: LogChannel.Resource); // 打印实际请求 URL，便于核对是否为三级域名
                    var req = (HttpWebRequest)WebRequest.Create(url);
                    req.Method = "PUT";
                    req.Date = utcNow; // 与签名 date 保持一致
                    req.Headers["Authorization"] = authorization;
                    req.ContentType = contentType;

                    req.ContentLength = data.Length;
                    using (var stream = req.GetRequestStream())
                        stream.Write(data, 0, data.Length);

                    using (var resp = (HttpWebResponse)req.GetResponse())
                    {
                        int code = (int)resp.StatusCode;
                        if (code < 200 || code >= 300)
                        {
                            error = $"HTTP {code}: {ReadResponseBody(resp)}";
                            return false;
                        }
                    }
                    return true;
                }
            }
            catch (WebException ex)
            {
                error = ex.Message;
                if (ex.Response is HttpWebResponse r)
                {
                    error += $" (HTTP {(int)r.StatusCode}): {ReadResponseBody(r)}";
                    // 附带本机签名串，便于与 OSS 返回的 StringToSign 对比
                    error += $" | 本机StringToSign=[{BuildStringToSign(objectKey)}]";
                }
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>读取 HTTP 错误/成功响应体文本（OSS 错误为 XML，含 Code/Message/StringToSign）</summary>
        private static string ReadResponseBody(HttpWebResponse resp)
        {
            try
            {
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string body = reader.ReadToEnd();
                    if (string.IsNullOrWhiteSpace(body)) return "(空响应体)";
                    // 截断，避免日志过长
                    return body.Length > 800 ? body.Substring(0, 800) : body;
                }
            }
            catch (Exception ex)
            {
                return $"(读取响应体失败: {ex.Message})";
            }
        }

        /// <summary>仅用于诊断：重建与 PutObject 相同的 StringToSign（不含 secret）</summary>
        private static string BuildStringToSign(string objectKey)
        {
            string contentType = objectKey.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? "application/json"
                : "application/octet-stream";
            string date = DateTime.UtcNow.ToString("ddd, dd MMM yyyy HH:mm:ss 'GMT'",
                System.Globalization.CultureInfo.InvariantCulture);
            string bucket = NormalizeBucketName(Bucket);
            string canonicalResource = $"/{bucket}/{objectKey}";
            return $"PUT\n\n{contentType}\n{date}\n{canonicalResource}";
        }

        /// <summary>收集目录下的远程 Catalog 文件（catalog_*.bin/.hash/.json，递归）</summary>
        private static void AddCatalogFiles(List<string> files, string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            foreach (var f in Directory.GetFiles(folder, "catalog_*.bin", SearchOption.AllDirectories))
                files.Add(f);
            foreach (var f in Directory.GetFiles(folder, "catalog_*.hash", SearchOption.AllDirectories))
                files.Add(f);
            foreach (var f in Directory.GetFiles(folder, "catalog_*.json", SearchOption.AllDirectories))
                files.Add(f);
        }


        private static string Md5File(string path)
        {
            using var md5 = MD5.Create();
            using var fs = File.OpenRead(path);
            var hash = md5.ComputeHash(fs);
            var sb = new StringBuilder(hash.Length * 2);
            foreach (var b in hash) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    /// <summary>
    /// OSS 上传配置窗口（Endpoint / Bucket / AK / SK / Prefix / Version）。
    /// 配置存 EditorPrefs（本机），AK/SK 请使用最小权限 RAM 子账号。
    /// </summary>
    public class OSSUploadConfigWindow : EditorWindow
    {
        private string endpoint;
        private string bucket;
        private string ak;
        private string sk;
        private string prefix;
        private string version;
        private bool showSecret;

        public static void Open()
        {
            var win = GetWindow<OSSUploadConfigWindow>("OSS 上传配置");
            win.minSize = new Vector2(460, 280);
        }

        private void OnEnable()
        {
            endpoint = AddressablesCdnUploader.Endpoint;
            bucket = AddressablesCdnUploader.Bucket;
            ak = AddressablesCdnUploader.AccessKey;
            sk = AddressablesCdnUploader.SecretKey;
            prefix = AddressablesCdnUploader.Prefix;
            version = AddressablesCdnUploader.VersionOverride;
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("阿里云 OSS 上传配置", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("配置仅保存在本机（EditorPrefs），不会提交到版本库。", EditorStyles.miniLabel);
            EditorGUILayout.Space(6);

            endpoint = EditorGUILayout.TextField("Endpoint", endpoint);
            bucket = EditorGUILayout.TextField("Bucket", bucket);
            ak = EditorGUILayout.TextField("AccessKey (AK)", ak);
            showSecret = EditorGUILayout.Toggle("显示 SecretKey", showSecret);
            sk = showSecret
                ? EditorGUILayout.TextField("SecretKey (SK)", sk)
                : EditorGUILayout.PasswordField("SecretKey (SK)", sk);
            prefix = EditorGUILayout.TextField("对象前缀 Prefix", prefix);
            EditorGUILayout.HelpBox("Prefix 支持 {version} 占位，如 gear/{version}，将生成 gear/v0.1.0/{platform}/ 目录。", MessageType.Info);
            version = EditorGUILayout.TextField("Version（留空用 version.json）", version);

            EditorGUILayout.Space(10);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("保存", GUILayout.Height(30)))
            {
                string ep = endpoint.Trim().TrimEnd('/');
                if (!ep.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !ep.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    ep = "https://" + ep;
                }
                AddressablesCdnUploader.Endpoint = ep;
                AddressablesCdnUploader.Bucket = AddressablesCdnUploader.NormalizeBucketName(bucket); // 自动剥离 .oss-xxx.aliyuncs.com 后缀
                AddressablesCdnUploader.AccessKey = ak.Trim();
                AddressablesCdnUploader.SecretKey = sk.Trim();
                AddressablesCdnUploader.Prefix = string.IsNullOrWhiteSpace(prefix) ? "gear/{version}" : prefix.Trim();
                AddressablesCdnUploader.VersionOverride = version.Trim();
                EditorUtility.DisplayDialog("OSS 上传配置", "配置已保存。", "确定");
                Close();
            }
            if (GUILayout.Button("取消", GUILayout.Height(30)))
            {
                Close();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("注意事项：", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "1. AK/SK 建议使用最小权限 RAM 子账号（仅 oss:PutObject）。\n" +
                "2. 上传不设置对象 ACL；请把 Bucket 权限设为「公共读」（阿里云默认禁止 public ACL，对象需靠 Bucket 级权限公开可读）。\n" +
                "3. 增量依据本机 Build/Addressables/upload_state.json，删除该文件即强制全量。",
                MessageType.Warning);
        }
    }
}
