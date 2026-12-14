using UnityEngine;
using UnityEngine.EventSystems;

namespace Gear.Utilities.UI.Widgets
{
    /// <summary>把单个成员的指针进入/离开事件转发给组，避免组根节点收不到子节点 hover。</summary>
    [DisallowMultipleComponent]
    internal sealed class GearButtonGroupDimmerMember : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private GearButtonGroupDimmer owner;
        private int index;

        public void Bind(GearButtonGroupDimmer target, int memberIndex)
        {
            owner = target;
            index = memberIndex;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (owner != null) owner.NotifyMemberEnter(index);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (owner != null) owner.NotifyMemberExit(index);
        }
    }
}
