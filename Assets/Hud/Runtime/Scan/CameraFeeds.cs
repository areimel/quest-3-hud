using System;
using UnityEngine;

namespace Hud
{
    /// <summary>Any camera-based visor mode gets its feed here: the headset's camera, or off it a photo.</summary>
    public static class CameraFeeds
    {
        public static ICameraFeed Create(Func<bool> detectorIdle, DepthLocator depth = null)
        {
            if (Application.isMobilePlatform) return new QuestCameraFeed(detectorIdle, depth);
            return new StillCameraFeed(detectorIdle);
        }
    }
}
