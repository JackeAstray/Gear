using Gear.Common;
using Gear.Base;
using Gear.Framework.Runtime.Resources;
using Cysharp.Threading.Tasks;
using R3;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gear.Framework.Runtime.UIToolkit
{
    /// <summary>
    /// UI Toolkit 系统 —— 基于 UIDocument + UXML/USS 的声明式 UI 模块。
    /// 与现有 UISystem (uGUI/Canvas) 并存，可按界面粒度混用两种 UI 方案。
    /// </summary>
    [ModuleOrder(110, typeof(Gear.Framework.Runtime.Resources.ResourcesSystem))]
    public partial class UIToolkitSystem : ICustomSystem, ISystemDisposable, ICustomSystemCancellableInit
    {
        #region 单例与初始化

        private static readonly Lazy<UIToolkitSystem> instance = new(() => new UIToolkitSystem());
        public static UIToolkitSystem Instance => instance.Value;

        /// <summary>
        /// 引擎已启动时取注册实例；否则回退到单例（编辑器 / 预初始化 / 独立使用）。
        /// 调用方统一用本方法，避免直接散落 <c>Xxx.Instance</c>；注册点仍必须用 <c>Instance</c>。
        /// </summary>
        public static UIToolkitSystem GetOrInstance()
        {
            return Gear.Framework.Runtime.Modules.TryGet(out UIToolkitSystem system) ? system : Instance;
        }

        public bool IsInited { get; private set; }

        /// <summary>初始化代次：Clear/重新 Init 会递增，用于让在途 Init 的 await 续体失效</summary>
        private int initGeneration;

        private double initProgress = 0;
        public double InitProgress { get { return initProgress; } }
        #endregion

        #region 核心组件

        /// <summary>全局 UIDocument（挂载在 DontDestroyOnLoad 的 GameObject 上）</summary>
        public UIDocument GlobalDocument { get; private set; }

        /// <summary>全局根 VisualElement</summary>
        public VisualElement RootVisualElement => GlobalDocument != null
            ? GlobalDocument.rootVisualElement
            : null;

        /// <summary>PanelSettings 配置（决定缩放、分辨率等）</summary>
        private PanelSettings panelSettings;
        /// <summary>panelSettings 是否是缺失资源时 CreateInstance 出来的兜底对象（Clear 时要销毁）</summary>
        private bool panelSettingsCreatedFallback;

        /// <summary>全局样式表（所有面板共享）</summary>
        private StyleSheet globalStyleSheet;
        #endregion

        #region 面板管理

        /// <summary>所有已打开面板的实例（面板名 → 面板实例）</summary>
        private readonly Dictionary<string, UIToolkitPanel> panelInstances
            = new Dictionary<string, UIToolkitPanel>(32);

        /// <summary>面板栈（用于层级管理、返回栈等）</summary>
        private readonly Stack<UIToolkitPanel> panelStack = new Stack<UIToolkitPanel>();
        // RebuildStackWithout 的复用缓冲（避免每次关面板分配新栈）
        private readonly List<UIToolkitPanel> rebuildBuffer = new List<UIToolkitPanel>();

        /// <summary>在途异步打开信号（SingleFlightLoader 并发去重：同名面板等待同一结果，避免双方各自实例化产生孤儿面板）</summary>
        private readonly Dictionary<string, PendingPanelLoad> panelLoads = new();

        /// <summary>
        /// 面板生命周期代次：Clear() 递增。OpenPanelAsync 在每个 await 之后复查它，
        /// 避免"Clear 已经清空缓存/销毁 UIDocument 之后，旧续体又把资源写回缓存、把面板挂到已销毁的根上"。
        /// </summary>
        private int panelLifecycleGeneration;
        private bool clearingPanels;

        /// <summary>面板 UXML 资源缓存（面板名 → VisualTreeAsset）</summary>
        private readonly Dictionary<string, VisualTreeAsset> panelAssetCache
            = new Dictionary<string, VisualTreeAsset>(32);

        /// <summary>面板 USS 样式缓存（面板名 → StyleSheet）</summary>
        private readonly Dictionary<string, StyleSheet> panelStyleCache
            = new Dictionary<string, StyleSheet>(32);
        #endregion

        #region R3 响应式事件

        /// <summary>面板打开事件</summary>
        public Subject<UIToolkitPanel> OnPanelOpenSubject { get; private set; } = new Subject<UIToolkitPanel>();

        /// <summary>面板关闭事件</summary>
        public Subject<UIToolkitPanel> OnPanelCloseSubject { get; private set; } = new Subject<UIToolkitPanel>();
        #endregion

        #region 资源路径常量

        /// <summary>UXML 资源路径前缀（相对于 Resources 文件夹）</summary>
        private const string UXML_PATH_PREFIX = "UI/UIToolkit/";

        /// <summary>USS 资源路径前缀（相对于 Resources 文件夹）</summary>
        private const string USS_PATH_PREFIX = "UI/UIToolkit/Styles/";

        /// <summary>全局 PanelSettings 资源路径</summary>
        private const string PANEL_SETTINGS_PATH = "UI/UIToolkit/GlobalPanelSettings";

        /// <summary>全局样式表路径</summary>
        private const string GLOBAL_STYLE_PATH = "UI/UIToolkit/Styles/Global";

        /// <summary>全局主题样式表路径（PanelSettings.themeStyleSheet 必需项）</summary>
        private const string GLOBAL_THEME_PATH = "UI/UIToolkit/GlobalTheme";
        #endregion

        #region 初始化 / 清理

        public UniTask Init() => InitCore(default);

        async UniTask ICustomSystemCancellableInit.Init(CancellationToken ct) => await InitCore(ct);

        private async UniTask InitCore(CancellationToken ct)
        {
            initProgress = 0;
            IsInited = false;
            // 初始化代次：LoadPanelSettingsAsync 含 await，期间 Clear/重启后不能继续写入 IsInited
            int myGeneration = ++initGeneration;

            // 重建 R3 Subject（Clear() 已 Dispose，重初始化时必须重建，
            // 否则 OpenPanel 中的 OnNext 会抛 ObjectDisposedException）
            OnPanelOpenSubject ??= new Subject<UIToolkitPanel>();
            OnPanelCloseSubject ??= new Subject<UIToolkitPanel>();

            // 1. 创建全局 UIDocument
            CreateGlobalDocument();
            initProgress = 30;

            // 2. 加载 PanelSettings
            await LoadPanelSettingsAsync();
            ct.ThrowIfCancellationRequested();
            if (myGeneration != initGeneration) return;
            initProgress = 60;

            // 3. 预加载全局样式表
            LoadGlobalStyleSheet();
            initProgress = 80;

            initProgress = 100;
            IsInited = true;
            Log.Debug("[UIToolkitSystem] 初始化完成");
        }

        public void Clear()
        {
            if (clearingPanels) return;
            clearingPanels = true;
            try { ClearCore(); }
            finally { clearingPanels = false; }
        }

        private void ClearCore()
        {
            Log.Debug("[UIToolkitSystem] 清除数据");
            // 使在途 Init 的续体失效
            initGeneration++;
            // 使在途 OpenPanelAsync 的续体失效（见 panelLifecycleGeneration 注释）
            panelLifecycleGeneration++;

            // 关闭所有面板。快照遍历：OnClose 是用户代码，若面板在 OnClose 中调用 ClosePanel
            // 修改 panelInstances，foreach 会抛 InvalidOperationException。
            // 逐面板隔离：单个面板 OnClose 异常不应中断整轮清理（否则缓存清空与 Subject 释放被跳过）。
            var closingPanels = new List<KeyValuePair<string, UIToolkitPanel>>(panelInstances);
            panelInstances.Clear();
            panelStack.Clear();
            foreach (var kvp in closingPanels)
            {
                try
                {
                    kvp.Value?.OnClose();
                }
                catch (Exception ex)
                {
                    Log.Error("[UIToolkitSystem] Clear 时面板 {0} OnClose 异常（已隔离）: {1}", kvp.Key, ex.Message);
                }
            }
            // 完成并清空在途打开信号：等待中的 OpenPanelAsync 恢复后经 RootVisualElement==null 校验返回 null
            CancelAllLoadingPanels();
            // 归还 ResourcesSystem 引用计数：panelAssetCache 与全局样式/设置均以 isCache:true 加载，
            // 仅清字典会泄漏引用（资源驻留内存直到 ResourcesSystem.Clear）
            foreach (var key in panelAssetCache.Keys)
            {
                Modules.Get<ResourcesSystem>().DeleteAssetCache(UXML_PATH_PREFIX + key);
            }
            if (globalStyleSheet != null)
            {
                Modules.Get<ResourcesSystem>().DeleteAssetCache(GLOBAL_STYLE_PATH);
                globalStyleSheet = null;
            }
            // 主题样式表同样是 isCache:true 加载的；不归还的话每次 Clear/Init 都会多一份引用。
            // 未通过本系统加载时该 key 未登记，DeleteAssetCache 是安全空操作。
            if (Modules.TryGet(out ResourcesSystem resources)) resources.DeleteAssetCache(GLOBAL_THEME_PATH);
            // panelSettings 可能为 null/已销毁；DeleteAssetCache 对未登记 key 为安全空操作
            if (panelSettings != null)
            {
                Modules.Get<ResourcesSystem>().DeleteAssetCache(PANEL_SETTINGS_PATH);
            }
            panelAssetCache.Clear();
            panelStyleCache.Clear();

            // 释放 R3 Subject（置 null 以便 Init() 中 ??= 重建）
            OnPanelOpenSubject?.Dispose();
            OnPanelOpenSubject = null;
            OnPanelCloseSubject?.Dispose();
            OnPanelCloseSubject = null;

            // 销毁全局 UIDocument
            if (GlobalDocument != null)
            {
                UnityEngine.Object.Destroy(GlobalDocument.gameObject);
                GlobalDocument = null;
            }

            // 缺失资源时 CreateInstance 的 PanelSettings 不由 ResourcesSystem 管理，必须手动销毁
            if (panelSettingsCreatedFallback && panelSettings != null)
            {
                UnityEngine.Object.Destroy(panelSettings);
                panelSettings = null;
            }
            panelSettingsCreatedFallback = false;

            IsInited = false;
        }
        #endregion

        #region 初始化细节

        private void CreateGlobalDocument()
        {
            var go = new GameObject("[UIToolkitRoot]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            GlobalDocument = go.AddComponent<UIDocument>();

            // 设置 PanelSettings（如果已加载）
            if (panelSettings != null)
            {
                GlobalDocument.panelSettings = panelSettings;
            }
        }

        private async UniTask LoadPanelSettingsAsync()
        {
            panelSettings = await Modules.Get<ResourcesSystem>()
                .LoadAsync<PanelSettings>(PANEL_SETTINGS_PATH, isCache: true);
            panelSettingsCreatedFallback = false;

            if (panelSettings == null)
            {
                // 没有 PanelSettings 资源 → 运行时新建兜底。
                // 注意：Unity 6 下 CreateInstance 的 PanelSettings 无主题样式表时 UI 不渲染，
                // 该降级路径实际不可用，必须报 Error 提示创建资源。
                Log.Error("[UIToolkitSystem] 未找到 PanelSettings 资源（Resources/{0}），UI Toolkit 面板将无法渲染。" +
                    "请在 Resources/{0} 下创建 PanelSettings 并绑定 Theme Style Sheet。", PANEL_SETTINGS_PATH);
                panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
                panelSettingsCreatedFallback = true;
            }

            // 确保 PanelSettings 有 Theme Style Sheet（Unity 6 强制要求，否则 UI 不渲染）
            EnsureThemeStyleSheet();

            if (GlobalDocument != null)
            {
                GlobalDocument.panelSettings = panelSettings;
            }
        }

        /// <summary>
        /// 确保 PanelSettings 已设置 Theme Style Sheet。
        /// Unity 6+ 中 PanelSettings 必须绑定一个主题 TSS 文件，否则 UI 无法正常渲染。
        /// </summary>
        private void EnsureThemeStyleSheet()
        {
            if (panelSettings == null) return;

            // 已有主题则跳过
            if (panelSettings.themeStyleSheet != null) return;

            // 尝试从 Resources 加载自定义主题（ThemeStyleSheet 是 .tss 资源）
            var theme = Modules.Get<ResourcesSystem>()
                .Load<ThemeStyleSheet>(GLOBAL_THEME_PATH, isCache: true);

            if (theme != null)
            {
                panelSettings.themeStyleSheet = theme;
                Log.Debug("[UIToolkitSystem] 已加载自定义主题样式表");
                return;
            }

            // 无可用主题 → 运行时 UI 整体不可见（非“渲染异常”级别），必须报错
            Log.Error(
                "[UIToolkitSystem] PanelSettings 缺少 Theme Style Sheet，UI Toolkit 面板将不渲染！\n" +
                "  → 解决方法：在 Unity Editor 中选中 PanelSettings 资源，\n" +
                "  → 将 Theme Style Sheet 字段设置为 Unity 默认主题文件。\n" +
                "  → 默认主题通常位于：Packages/com.unity.ui/... 或创建一个 .tss 文件放入 Resources/UI/UIToolkit/GlobalTheme.tss");
        }

        private void LoadGlobalStyleSheet()
        {
            globalStyleSheet = Modules.Get<ResourcesSystem>()
                .Load<StyleSheet>(GLOBAL_STYLE_PATH, isCache: true);
            if (globalStyleSheet != null && RootVisualElement != null)
            {
                RootVisualElement.styleSheets.Add(globalStyleSheet);
            }
        }
        #endregion



        #region 面板操作 —— 关闭

        /// <summary>
        /// 关闭面板
        /// </summary>
        public void ClosePanel(string panelName)
        {
            if (string.IsNullOrWhiteSpace(panelName)) return;
            CancelLoadingPanel(panelName);
            if (!panelInstances.TryGetValue(panelName, out var panel)) return;

            // 先移除旧实例，避免 OnClose 再次关闭自身或误删同名新面板。
            panelInstances.Remove(panelName);
            RebuildStackWithout(panel);
            try
            {
                panel.OnClose();
            }
            catch (Exception ex)
            {
                Log.Error("[UIToolkitSystem] 面板 {0} OnClose 异常（已隔离）: {1}", panelName, ex.Message);
            }

            // 订阅者异常隔离：坏订阅者不应中断关闭流程
            try
            {
                OnPanelCloseSubject?.OnNext(panel);
            }
            catch (Exception ex)
            {
                Log.Error("[UIToolkitSystem] OnPanelCloseSubject 订阅者异常（已隔离）: {0}", ex.Message);
            }
            Log.Debug("[UIToolkitSystem] 关闭面板: {0}", panelName);
        }

        /// <summary>
        /// 安全派发面板打开事件（订阅者异常隔离，不中断打开流程）
        /// </summary>
        private void SafeOpenNotify(UIToolkitPanel panel)
        {
            try
            {
                OnPanelOpenSubject?.OnNext(panel);
            }
            catch (Exception ex)
            {
                Log.Error("[UIToolkitSystem] OnPanelOpenSubject 订阅者异常（已隔离）: {0}", ex.Message);
            }
        }

        /// <summary>
        /// 关闭顶层面板
        /// </summary>
        public void CloseTopPanel()
        {
            if (panelStack.Count > 0)
            {
                var top = panelStack.Peek();
                ClosePanel(top.PanelName);
            }
        }

        /// <summary>
        /// 关闭所有面板
        /// </summary>
        public void CloseAllPanels()
        {
            var names = new List<string>(panelInstances.Keys);
            foreach (var name in names)
            {
                ClosePanel(name);
            }
        }

        private void RebuildStackWithout(UIToolkitPanel target)
        {
            // 复用成员缓冲列表（避免每次关面板 new Stack 分配）
            rebuildBuffer.Clear();
            while (panelStack.Count > 0)
            {
                var p = panelStack.Pop();
                if (p != target) rebuildBuffer.Add(p);
            }
            for (int i = rebuildBuffer.Count - 1; i >= 0; i--)
            {
                panelStack.Push(rebuildBuffer[i]);
            }
            rebuildBuffer.Clear();
        }
        #endregion

        #region 面板查询

        /// <summary>
        /// 获取已打开的面板实例
        /// </summary>
        public T GetPanel<T>(string panelName) where T : UIToolkitPanel
        {
            panelInstances.TryGetValue(panelName, out var panel);
            return panel as T;
        }

        /// <summary>
        /// 获取已打开的面板实例（泛型名称）
        /// </summary>
        public T GetPanel<T>() where T : UIToolkitPanel
        {
            return GetPanel<T>(typeof(T).Name);
        }

        /// <summary>
        /// 判断面板是否已打开
        /// </summary>
        public bool IsPanelOpen(string panelName)
        {
            return panelInstances.ContainsKey(panelName);
        }
        #endregion
    }
}
