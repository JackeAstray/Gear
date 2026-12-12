using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Gear.Framework.Runtime.Resources;

namespace Gear.Framework.Runtime.Languages
{
    /// <summary>
    /// 本地化资源异步加载：Addressables 可用时优先，失败/关闭时回退 Resources。
    /// 资源地址约定：Localization/Assets/{locale}/{key}
    /// </summary>
    public static class LocalizationAssetLoader
    {
        public static async UniTask<T> LoadAsync<T>(string assetKey, string locale,
            CancellationToken ct = default) where T : Object
        {
            if (string.IsNullOrEmpty(assetKey)) return null;
            string normalized = LocalizationDatabase.NormalizeLocale(locale);
            if (string.IsNullOrEmpty(normalized)) return null;
            string path = "Localization/Assets/" + normalized + "/" + assetKey;

            if (Gear.Framework.Runtime.Modules.TryGet(out AddressableSystem addressables) &&
                addressables != null && addressables.IsInited && addressables.Mode != AddressablesMode.Off)
            {
                try
                {
                    T asset = await addressables.LoadWithFallbackAsync<T>(path, path, null, ct);
                    if (asset != null) return asset;
                }
                catch (System.Exception)
                {
                    // Addressables 失败时继续走 Resources 兜底。
                }
            }

            return UnityEngine.Resources.Load<T>(path);
        }
    }
}
