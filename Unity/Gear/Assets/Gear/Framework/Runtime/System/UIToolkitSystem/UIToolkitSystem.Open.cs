using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Gear.Common;
using Gear.Framework.Runtime.Resources;
using UnityEngine.UIElements;

namespace Gear.Framework.Runtime.UIToolkit
{
    public partial class UIToolkitSystem
    {
        #region 面板操作 —— 同步

        /// <summary>
        /// 同步打开面板（资源须已预加载或位于 Resources 目录）
        /// </summary>
        /// <typeparam name="T">面板类型</typeparam>
        /// <param name="panelName">面板名称（同时也是 UXML 文件名，不含扩展名）</param>
        /// <param name="data">传递给面板的数据</param>
        /// <returns>面板实例，失败返回 null</returns>
        public T OpenPanel<T>(string panelName, object data = null) where T : UIToolkitPanel, new()
        {
            if (clearingPanels || string.IsNullOrWhiteSpace(panelName)) return null;
            if (RootVisualElement == null)
            {
                Log.Error("[UIToolkitSystem] OpenPanel 失败：RootVisualElement 为空");
                return null;
            }

            // 已打开则直接返回
            if (panelInstances.TryGetValue(panelName, out var existing))
            {
                if (!(existing is T typed)) return null;
                if (typed.IsOpening) return typed;
                OpenAndNotify(typed, data);
                return typed;
            }
            if (panelLoads.ContainsKey(panelName)) return null;

            // 加载 UXML
            if (!panelAssetCache.TryGetValue(panelName, out var asset))
            {
                asset = Modules.Get<ResourcesSystem>()
                    .Load<VisualTreeAsset>($"{UXML_PATH_PREFIX}{panelName}", isCache: true);
                if (asset == null)
                {
                    Log.Error("[UIToolkitSystem] 无法加载 UXML: Resources/{0}{1}", UXML_PATH_PREFIX, panelName);
                    return null;
                }
                panelAssetCache[panelName] = asset;
            }

            // 实例化面板
            var panel = new T();
            panel.Initialize(panelName, asset, RootVisualElement, this);

            // 加载面板专属样式
            LoadPanelStyle(panelName, panel.Root);

            panelInstances[panelName] = panel;
            panelStack.Push(panel);

            OpenAndNotify(panel, data);

            Log.Debug("[UIToolkitSystem] 打开面板: {0}", panelName);
            return panel;
        }

        /// <summary>
        /// 同步打开面板（泛型参数自动推断面板名称 = typeof(T).Name）
        /// </summary>
        public T OpenPanel<T>(object data = null) where T : UIToolkitPanel, new()
        {
            return OpenPanel<T>(typeof(T).Name, data);
        }
        #endregion

        #region 面板操作 —— 异步

        /// <summary>
        /// 异步打开面板（支持异步加载 UXML 资源）
        /// </summary>
        /// <typeparam name="T">面板类型</typeparam>
        /// <param name="panelName">面板名称</param>
        /// <param name="data">传递给面板的数据</param>
        /// <returns>面板实例，失败返回 null</returns>
        public async UniTask<T> OpenPanelAsync<T>(string panelName, object data = null)
            where T : UIToolkitPanel, new()
        {
            try { return await OpenPanelInternalAsync<T>(panelName, data) as T; }
            catch (OperationCanceledException) { return null; }
        }

        private async UniTask<UIToolkitPanel> OpenPanelInternalAsync<T>(string panelName, object data)
            where T : UIToolkitPanel, new()
        {
            if (clearingPanels || string.IsNullOrWhiteSpace(panelName)) return null;
            if (RootVisualElement == null)
            {
                Log.Error("[UIToolkitSystem] OpenPanelAsync 失败：RootVisualElement 为空");
                return null;
            }

            // 已打开则直接返回
            if (panelInstances.TryGetValue(panelName, out var existing))
            {
                if (!(existing is T typed)) return existing;
                if (typed.IsOpening) return typed;
                OpenAndNotify(typed, data);
                return typed;
            }

            if (!panelLoads.TryGetValue(panelName, out var pending))
            {
                pending = new PendingPanelLoad();
                panelLoads.Add(panelName, pending);
                LoadAndOpenPanelAsync<T>(panelName, data, pending).Forget();
            }
            return await pending.Completion.Task;
        }

        private sealed class PendingPanelLoad
        {
            public readonly UniTaskCompletionSource<UIToolkitPanel> Completion = new();
            public bool Cancelled;
        }

        private void CancelLoadingPanel(string panelName)
        {
            if (panelLoads.Remove(panelName, out var pending))
            {
                pending.Cancelled = true;
                pending.Completion.TrySetCanceled();
            }
        }

        private void CancelAllLoadingPanels()
        {
            foreach (string key in new List<string>(panelLoads.Keys)) CancelLoadingPanel(key);
        }

        private void OpenAndNotify(UIToolkitPanel panel, object data)
        {
            panel.OnOpen(data);
            if (panelInstances.TryGetValue(panel.PanelName, out var current) && ReferenceEquals(current, panel))
                SafeOpenNotify(panel);
        }

        private async UniTask LoadAndOpenPanelAsync<T>(string panelName, object data, PendingPanelLoad pending)
            where T : UIToolkitPanel, new()
        {
            T panel = null;
            bool registered = false;
            Exception error = null;
            try
            {
                if (!panelAssetCache.TryGetValue(panelName, out var asset))
                {
                    var resources = Modules.Get<ResourcesSystem>();
                    string path = UXML_PATH_PREFIX + panelName;
                    asset = await resources.LoadAsync<VisualTreeAsset>(path, isCache: true);
                    if (pending.Cancelled)
                    {
                        if (asset != null) resources.DeleteAssetCache(path);
                        return;
                    }
                    if (asset != null) panelAssetCache[panelName] = asset;
                }
                if (asset == null || RootVisualElement == null)
                {
                    return;
                }

                var style = await LoadPanelStyleAsync(panelName);
                if (pending.Cancelled || RootVisualElement == null) return;
                panel = new T();
                panel.Initialize(panelName, asset, RootVisualElement, this);
                if (pending.Cancelled) return;
                if (style != null) panel.Root.styleSheets.Add(style);

                panelInstances.Add(panelName, panel);
                panelStack.Push(panel);
                registered = true;
                OpenAndNotify(panel, data);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                if (!registered && panel?.Root != null)
                {
                    try { panel.OnClose(); }
                    catch (Exception ex) { Log.Warning("[UIToolkitSystem] 清理未打开的面板时异常: {0}", ex.Message); }
                }
                if (panelLoads.TryGetValue(panelName, out var current) && ReferenceEquals(current, pending))
                    panelLoads.Remove(panelName);
                if (error != null) pending.Completion.TrySetException(error);
                else pending.Completion.TrySetResult(registered ? panel : null);
            }
        }

        /// <summary>等待面板加载及打开钩子完成。并发同名请求共用首次打开的数据。</summary>
        public async UniTask<PanelOpenResult<T>> OpenPanelWithResultAsync<T>(string panelName, object data = null)
            where T : UIToolkitPanel, new()
        {
            if (clearingPanels || string.IsNullOrWhiteSpace(panelName) || RootVisualElement == null)
                return new PanelOpenResult<T>(PanelOpenStatus.Unavailable);
            if (panelInstances.TryGetValue(panelName, out var existing) && !(existing is T))
                return new PanelOpenResult<T>(PanelOpenStatus.TypeMismatch);

            int generation = panelLifecycleGeneration;
            try
            {
                // 单飞加载可能由另一种面板类型发起，先保留实际类型。
                var panel = await OpenPanelInternalAsync<T>(panelName, data);
                if (generation != panelLifecycleGeneration)
                    return new PanelOpenResult<T>(PanelOpenStatus.Cancelled);
                if (panel == null) return new PanelOpenResult<T>(PanelOpenStatus.Unavailable);
                if (!(panel is T typed)) return new PanelOpenResult<T>(PanelOpenStatus.TypeMismatch);
                var result = await typed.WaitForOpen();
                return new PanelOpenResult<T>(result.Status, result.Panel as T, result.Error);
            }
            catch (OperationCanceledException)
            {
                return new PanelOpenResult<T>(PanelOpenStatus.Cancelled);
            }
            catch (Exception ex)
            {
                return new PanelOpenResult<T>(PanelOpenStatus.Failed, error: ex);
            }
        }

        public UniTask<PanelOpenResult<T>> OpenPanelWithResultAsync<T>(object data = null)
            where T : UIToolkitPanel, new() => OpenPanelWithResultAsync<T>(typeof(T).Name, data);

        /// <summary>
        /// 异步打开面板（泛型参数自动推断面板名称）
        /// </summary>
        public UniTask<T> OpenPanelAsync<T>(object data = null) where T : UIToolkitPanel, new()
        {
            return OpenPanelAsync<T>(typeof(T).Name, data);
        }
        #endregion
    }
}
