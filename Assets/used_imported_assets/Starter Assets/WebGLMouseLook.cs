using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
using UnityEngine.SceneManagement;
#endif

namespace StarterAssets
{
    // Shared by the room and training cameras. Desktop/Editor behavior is unchanged.
    public static class WebGLMouseLook
    {
        public static System.Func<bool> CanUseMouseLook;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void TssPointerLock_Init();
        [DllImport("__Internal")] private static extern void TssPointerLock_SetAllowed(bool allowed);
        [DllImport("__Internal")] private static extern bool TssPointerLock_IsActive();
        [DllImport("__Internal")] private static extern void TssPointerLock_Release();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            WebGLInput.stickyCursorLock = false;
            TssPointerLock_Init();
            SceneManager.activeSceneChanged += (_, __) => Release();
        }
#endif

        public static bool IsActive
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return TssPointerLock_IsActive();
#else
                return false;
#endif
            }
        }

        public static bool Filter(bool buttonHeld, bool allowed = true)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            allowed = allowed && Application.isFocused && (CanUseMouseLook == null || CanUseMouseLook());
            TssPointerLock_SetAllowed(allowed);
            bool active = allowed && IsActive;
            // The browser owns capture; do not queue Unity's deferred lock request.
            if (!active) Cursor.lockState = CursorLockMode.None;
            Cursor.visible = !active;
            return active;
#else
            return buttonHeld && allowed;
#endif
        }

        public static void Release()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            TssPointerLock_SetAllowed(false);
            TssPointerLock_Release();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
#endif
        }
    }
}
