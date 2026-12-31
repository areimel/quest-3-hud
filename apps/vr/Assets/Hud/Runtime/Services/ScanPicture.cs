using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>The one way a scan's picture is turned into bytes, for the server and the catalog.</summary>
    public static class ScanPicture
    {
        const int Quality = 80;

        /// <summary>The picture as a JPEG, or null if there is none or it cannot be read.</summary>
        public static byte[] Encode(Texture2D picture)
        {
            if (picture == null || !picture.isReadable) return null;
            try
            {
                var bytes = picture.EncodeToJPG(Quality);
                return bytes == null || bytes.Length == 0 ? null : bytes;
            }
            catch (UnityException e) { return Refused(e); }
            catch (ArgumentException e) { return Refused(e); }
        }

        static byte[] Refused(Exception e)
        {
            HudLog.Warn("scan", "Could not encode a picture: " + e.Message);
            return null;
        }
    }
}
