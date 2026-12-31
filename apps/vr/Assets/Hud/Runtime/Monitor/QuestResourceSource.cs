#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.XR;
// UnityEngine.XR has an XRStats of its own, so the provider's needs a name.
using ProviderStats = UnityEngine.XR.Provider.XRStats;

namespace Hud
{
    /// <summary>
    /// The Quest's own readings. Each one is taken and fails on its own, the slow ones less often than
    /// once a second. Main thread only. No Android permission is needed.
    /// </summary>
    public sealed class QuestResourceSource : IResourceSource
    {
        const long TemperatureEveryMs = 5 * 1000;
        const long StorageEveryMs = 60 * 1000;
        const int NoTemperature = int.MinValue;

        /// <summary>The latest value of every reading; <see cref="Read"/> hands out copies.</summary>
        readonly ResourceSample last = new ResourceSample();
        readonly ResourcePoll[] polls;
        readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();

        AndroidJavaObject activity, activityManager, memoryInfo, statFs, powerManager, batteryFilter;
        AndroidJavaClass trafficStats;
        string dataPath;
        IntPtr registerReceiver, getIntExtra, temperatureKey;   // the key is a global reference
        bool cpuLogged, gpuLogged, disposed;

        public QuestResourceSource()
        {
            polls = new[]
            {
                Poll("CPU load", 0, ReadCpu, () => last.CpuPercent = null),
                Poll("GPU load", 0, ReadGpu, () => last.GpuPercent = null),
                Poll("memory", 0, ReadMemory, () => last.RamUsedBytes = last.RamTotalBytes = null),
                Poll("storage", StorageEveryMs, ReadStorage,
                    () => last.StorageUsedBytes = last.StorageTotalBytes = null),
                Poll("received bytes", 0, ReadReceived, () => last.ReceivedBytes = null),
                Poll("sent bytes", 0, ReadSent, () => last.SentBytes = null),
                Poll("battery temperature", TemperatureEveryMs, ReadTemperature,
                    () => last.BatteryCelsius = null),
                Poll("thermal status", TemperatureEveryMs, ReadThermalStatus,
                    () => last.ThermalStatus = null)
            };
        }

        static ResourcePoll Poll(string name, long everyMs, Func<bool> read, Action clear)
        {
            return new ResourcePoll(name, everyMs, read, clear, line => HudLog.Warn("monitor", line));
        }

        public ResourceSample Read(long utcMs)
        {
            if (!disposed)
                for (int i = 0; i < polls.Length; i++) polls[i].Run(utcMs);
            return new ResourceSample
            {
                CpuPercent = last.CpuPercent,
                GpuPercent = last.GpuPercent,
                RamUsedBytes = last.RamUsedBytes,
                RamTotalBytes = last.RamTotalBytes,
                StorageUsedBytes = last.StorageUsedBytes,
                StorageTotalBytes = last.StorageTotalBytes,
                ReceivedBytes = last.ReceivedBytes,
                SentBytes = last.SentBytes,
                BatteryCelsius = last.BatteryCelsius,
                ThermalStatus = last.ThermalStatus
            };
        }

        // ---- Load ------------------------------------------------------------------------

        bool ReadCpu()
        {
            last.CpuPercent = Stat("perfmetrics.cpuutilavg", ref cpuLogged);
            return last.CpuPercent.HasValue;
        }

        bool ReadGpu()
        {
            last.GpuPercent = Stat("perfmetrics.gpuutil", ref gpuLogged);
            return last.GpuPercent.HasValue;
        }

        /// <summary>
        /// A statistic of the OpenXR display, as it comes. It is believed to be 0 to 100, which has not
        /// been seen on a headset, so the first one that is not zero is logged.
        /// </summary>
        float? Stat(string name, ref bool logged)
        {
            SubsystemManager.GetSubsystems(displays);
            for (int i = 0; i < displays.Count; i++)
            {
                float value;
                if (!displays[i].running || !ProviderStats.TryGetStat(displays[i], name, out value)) continue;
                if (float.IsNaN(value) || float.IsInfinity(value)) return null;
                if (!logged && value != 0f)
                {
                    logged = true;
                    HudLog.Info("monitor", "First " + name + " value: " + value + " (expected on a 0 to 100 scale)");
                }
                return value;
            }
            return null;
        }

        // ---- Memory, storage, network ----------------------------------------------------

        AndroidJavaObject Activity
        {
            get
            {
                if (activity != null) return activity;
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                return activity;
            }
        }

        AndroidJavaObject SystemService(string name)
        {
            return Activity.Call<AndroidJavaObject>("getSystemService", name);
        }

        bool ReadMemory()
        {
            if (activityManager == null) activityManager = SystemService("activity");
            if (memoryInfo == null) memoryInfo = new AndroidJavaObject("android.app.ActivityManager$MemoryInfo");
            activityManager.Call("getMemoryInfo", memoryInfo);
            long total = memoryInfo.Get<long>("totalMem");
            long available = memoryInfo.Get<long>("availMem");
            last.RamTotalBytes = total;
            last.RamUsedBytes = total - available;
            return true;
        }

        bool ReadStorage()
        {
            if (dataPath == null) dataPath = Application.persistentDataPath;
            // A StatFs answers from the moment it was made or last restated.
            if (statFs == null) statFs = new AndroidJavaObject("android.os.StatFs", dataPath);
            else statFs.Call("restat", dataPath);
            long total = statFs.Call<long>("getTotalBytes");
            long available = statFs.Call<long>("getAvailableBytes");
            last.StorageTotalBytes = total;
            last.StorageUsedBytes = total - available;
            return true;
        }

        bool ReadReceived()
        {
            last.ReceivedBytes = Traffic("getTotalRxBytes");
            return last.ReceivedBytes.HasValue;
        }

        bool ReadSent()
        {
            last.SentBytes = Traffic("getTotalTxBytes");
            return last.SentBytes.HasValue;
        }

        /// <summary>Null for TrafficStats.UNSUPPORTED, which is -1.</summary>
        long? Traffic(string method)
        {
            if (trafficStats == null) trafficStats = new AndroidJavaClass("android.net.TrafficStats");
            long bytes = trafficStats.CallStatic<long>(method);
            return bytes < 0 ? (long?)null : bytes;
        }

        // ---- Temperature -----------------------------------------------------------------

        bool ReadThermalStatus()
        {
            if (powerManager == null) powerManager = SystemService("power");
            last.ThermalStatus = powerManager.Call<int>("getCurrentThermalStatus");
            return true;
        }

        /// <summary>
        /// Reads the sticky battery broadcast. registerReceiver is called through raw JNI because its
        /// receiver must be null, and AndroidJavaObject.Call cannot tell the type of a null argument to
        /// find the method. Raw calls neither throw Java exceptions nor free local references, so both
        /// are done here.
        /// </summary>
        bool ReadTemperature()
        {
            if (batteryFilter == null)
                batteryFilter = new AndroidJavaObject("android.content.IntentFilter",
                    "android.intent.action.BATTERY_CHANGED");
            if (registerReceiver == IntPtr.Zero)
            {
                registerReceiver = AndroidJNI.GetMethodID(Activity.GetRawClass(), "registerReceiver",
                    "(Landroid/content/BroadcastReceiver;Landroid/content/IntentFilter;)Landroid/content/Intent;");
                ThrowJavaException();
            }
            if (temperatureKey == IntPtr.Zero)
            {
                IntPtr local = AndroidJNI.NewStringUTF("temperature");
                temperatureKey = AndroidJNI.NewGlobalRef(local);
                AndroidJNI.DeleteLocalRef(local);
            }

            var register = new jvalue[2];
            register[0].l = IntPtr.Zero;
            register[1].l = batteryFilter.GetRawObject();
            IntPtr intent = AndroidJNI.CallObjectMethod(Activity.GetRawObject(), registerReceiver, register);
            ThrowJavaException();

            int tenths = NoTemperature;
            if (intent != IntPtr.Zero)
            {
                try
                {
                    if (getIntExtra == IntPtr.Zero)
                    {
                        IntPtr intentClass = AndroidJNI.GetObjectClass(intent);
                        getIntExtra = AndroidJNI.GetMethodID(intentClass, "getIntExtra", "(Ljava/lang/String;I)I");
                        AndroidJNI.DeleteLocalRef(intentClass);
                        ThrowJavaException();
                    }
                    var extra = new jvalue[2];
                    extra[0].l = temperatureKey;
                    extra[1].i = NoTemperature;
                    tenths = AndroidJNI.CallIntMethod(intent, getIntExtra, extra);
                    ThrowJavaException();
                }
                finally { AndroidJNI.DeleteLocalRef(intent); }
            }
            last.BatteryCelsius = tenths == NoTemperature ? (float?)null : tenths / 10f;
            return last.BatteryCelsius.HasValue;
        }

        /// <summary>Turns a pending Java exception from a raw JNI call into a C# one.</summary>
        static void ThrowJavaException()
        {
            IntPtr thrown = AndroidJNI.ExceptionOccurred();
            if (thrown == IntPtr.Zero) return;
            AndroidJNI.ExceptionClear();
            AndroidJNI.DeleteLocalRef(thrown);
            throw new InvalidOperationException("A Java call failed.");
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            activityManager?.Dispose();
            memoryInfo?.Dispose();
            statFs?.Dispose();
            powerManager?.Dispose();
            batteryFilter?.Dispose();
            trafficStats?.Dispose();
            activity?.Dispose();
            if (temperatureKey != IntPtr.Zero) AndroidJNI.DeleteGlobalRef(temperatureKey);
            temperatureKey = IntPtr.Zero;
        }
    }
}
#endif
