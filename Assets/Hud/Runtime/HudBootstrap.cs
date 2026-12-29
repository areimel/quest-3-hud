using UnityEngine;

namespace Hud
{
    /// <summary>
    /// Starts the HUD without anything being placed in the scene: the scene holds only the XR rig,
    /// and the whole HUD is built from code (PRD section 7.3).
    /// </summary>
    public static class HudBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            if (HudApp.Instance != null) return;
            var go = new GameObject("HUD");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<HudApp>();
        }
    }
}
