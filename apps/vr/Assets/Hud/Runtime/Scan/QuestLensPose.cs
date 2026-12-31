using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// Where the left passthrough camera sits on the head, read from Android's camera characteristics.
    /// </summary>
    public static class QuestLensPose
    {
        const string SourceKey = "com.meta.extra_metadata.camera_source";
        const string PositionKey = "com.meta.extra_metadata.position";

        static Pose? cached;

        /// <summary>Identity outside a headset, or if the pose cannot be read.</summary>
        public static Pose HeadFromCamera()
        {
            if (Application.isEditor || Application.platform != RuntimePlatform.Android) return Pose.identity;
            if (cached.HasValue) return cached.Value;

            try
            {
                cached = Read();
            }
            catch (Exception e)
            {
                HudLog.Warn("camera", "Camera pose not read: " + e.Message);
                cached = Pose.identity;
            }
            return cached.Value;
        }

        static Pose Read()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var cameras = activity.Call<AndroidJavaObject>("getSystemService", "camera"))
            {
                foreach (string id in cameras.Call<string[]>("getCameraIdList"))
                {
                    using (var characteristics = cameras.Call<AndroidJavaObject>("getCameraCharacteristics", id))
                    {
                        if (!IsLeftPassthrough(characteristics)) continue;

                        float[] t = Floats(characteristics, "LENS_POSE_TRANSLATION");
                        float[] r = Floats(characteristics, "LENS_POSE_ROTATION");
                        // Android's z points back and its rotation maps the other way round.
                        return new Pose(new Vector3(t[0], t[1], -t[2]),
                            Quaternion.Inverse(new Quaternion(-r[0], -r[1], r[2], r[3])) * Quaternion.Euler(180f, 0f, 0f));
                    }
                }
            }
            throw new InvalidOperationException("No left passthrough camera.");
        }

        /// <summary>Meta's own keys: source 0 is passthrough and position 0 is left.</summary>
        static bool IsLeftPassthrough(AndroidJavaObject characteristics)
        {
            bool passthrough = false, left = false;
            using (var keys = characteristics.Call<AndroidJavaObject>("getKeys"))
            {
                int count = keys.Call<int>("size");
                for (int i = 0; i < count; i++)
                {
                    using (var key = keys.Call<AndroidJavaObject>("get", i))
                    {
                        string name = key.Call<string>("getName");
                        if (name != SourceKey && name != PositionKey) continue;

                        sbyte[] value = characteristics.Call<sbyte[]>("get", key);
                        bool zero = value != null && value.Length == 1 && value[0] == 0;
                        if (name == SourceKey) passthrough = zero;
                        else left = zero;
                    }
                }
            }
            return passthrough && left;
        }

        static float[] Floats(AndroidJavaObject characteristics, string field)
        {
            using (var key = characteristics.GetStatic<AndroidJavaObject>(field))
                return characteristics.Call<float[]>("get", key);
        }
    }
}
