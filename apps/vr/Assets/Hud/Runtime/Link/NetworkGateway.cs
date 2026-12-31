using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The gateway of the network the headset is on. On a phone's hotspot that is the phone, which makes
    /// it worth a try when none of the phone's saved addresses answers.
    /// </summary>
    public static class NetworkGateway
    {
        /// <summary>The active network's local IPv4 default gateway, or null; always null off the headset.</summary>
        public static string Read()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var manager = activity.Call<AndroidJavaObject>("getSystemService", "connectivity"))
                {
                    if (manager == null) return null;
                    using (var network = manager.Call<AndroidJavaObject>("getActiveNetwork"))
                    {
                        if (network == null) return null;
                        using (var properties = manager.Call<AndroidJavaObject>("getLinkProperties", network))
                        {
                            if (properties == null) return null;
                            using (var routes = properties.Call<AndroidJavaObject>("getRoutes"))
                                return routes == null ? null : GatewayIn(routes);
                        }
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("[HUD] Phone link: no gateway, " + e.GetType().Name); }
#endif
            return null;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static string GatewayIn(AndroidJavaObject routes)
        {
            int count = routes.Call<int>("size");
            for (int i = 0; i < count; i++)
            {
                using (var route = routes.Call<AndroidJavaObject>("get", i))
                {
                    if (route == null || !route.Call<bool>("isDefaultRoute")) continue;
                    using (var gateway = route.Call<AndroidJavaObject>("getGateway"))
                    {
                        if (gateway == null) continue;
                        string host = gateway.Call<string>("getHostAddress");
                        if (PairingPayload.IsLocalIPv4(host)) return host;
                    }
                }
            }
            return null;
        }
#endif
    }
}
