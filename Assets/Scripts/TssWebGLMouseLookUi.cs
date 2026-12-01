using StarterAssets;
using UnityEngine;
using UnityEngine.EventSystems;

public static class TssWebGLMouseLookUi
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        WebGLMouseLook.CanUseMouseLook = () =>
            !(TssRuntimeUi.Instance && TssRuntimeUi.Instance.IsGameplayInputBlocked)
            && (WebGLMouseLook.IsActive || !EventSystem.current || !EventSystem.current.IsPointerOverGameObject());
    }
#endif
}
