using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace Gear.UI.Showcase
{
    /// <summary>
    /// 场景内置展厅的启动器：场景里已经有 ShowcaseUIPlane 预制体实例时，
    /// 在 Start 里补 EventSystem 并调用窗口的烘焙初始化，不再走 UISystem 的运行时开窗。
    /// </summary>
    [AddComponentMenu("Gear/UI Showcase Scene Root")]
    public sealed class ShowcaseSceneRoot : MonoBehaviour
    {
        private void Start()
        {
            EnsureEventSystem();

            ShowcaseUIPlane plane = GetComponentInChildren<ShowcaseUIPlane>(true);
            if (plane == null) plane = FindFirstObjectByType<ShowcaseUIPlane>(FindObjectsInactive.Include);
            if (plane != null) plane.ActivateInScene();
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;

            var eventSystem = new GameObject("Event System", typeof(EventSystem),
                typeof(InputSystemUIInputModule));
            eventSystem.transform.SetParent(null, false);
        }
    }
}
