namespace Gear.Utilities.UI.Styling
{
    /// <summary>
    /// 样式目标：由 <see cref="GearStyleService"/> 统一广播，组件自己决定哪些属性被覆盖。
    /// </summary>
    public interface IGearStyleHandler
    {
        /// <summary>应用一套预设；transitionSeconds=0 表示立即生效。</summary>
        void ApplyStyle(GearStylePreset preset, float transitionSeconds);
    }
}
