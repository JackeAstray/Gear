using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace Gear.Framework.Runtime.UIToolkit
{
    public partial class UIToolkitSystem
    {
        #region 样式加载

        /// <summary>
        /// 同步加载面板专属 USS 样式表（可选，不存在时不报错）
        /// </summary>
        private void LoadPanelStyle(string panelName, VisualElement root)
        {
            // 使用 Resources.Load 直接加载（不存在时返回 null，不打 Error）
            var style = UnityEngine.Resources.Load<StyleSheet>($"{USS_PATH_PREFIX}{panelName}");
            if (style != null)
            {
                root.styleSheets.Add(style);
                panelStyleCache[panelName] = style;
            }
        }

        /// <summary>
        /// 异步加载面板专属 USS 样式表（可选，不存在时不报错）
        /// </summary>
        private async UniTask<StyleSheet> LoadPanelStyleAsync(string panelName)
        {
            var request = UnityEngine.Resources.LoadAsync<StyleSheet>($"{USS_PATH_PREFIX}{panelName}");
            await request.ToUniTask();
            return request.asset as StyleSheet;
        }
        #endregion
    }
}
