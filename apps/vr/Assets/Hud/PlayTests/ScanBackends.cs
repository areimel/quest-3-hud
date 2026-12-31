using NUnit.Framework;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hud.PlayTests
{
    /// <summary>
    /// The backends the real detector is tested on: the editor's default, the CPU, and the one the headset
    /// uses, GPU compute.
    /// </summary>
    internal static class ScanBackends
    {
        public static readonly BackendType[] All = { BackendType.CPU, BackendType.GPUCompute };

        /// <summary>Ignores the running test if the backend needs a GPU this run does not have.</summary>
        public static void Require(BackendType backend)
        {
            if (backend != BackendType.GPUCompute) return;
            // The editor's OpenGL compute gives wrong, changing output for YOLO11n (seen on Mesa radeonsi);
            // Vulkan, which the headset uses, is right. tools/test.sh runs these on Vulkan.
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.OpenGLCore)
                Assert.Ignore("GPU compute is not tested on OpenGL; run with -force-vulkan, as tools/test.sh does.");
            if (SystemInfo.supportsComputeShaders && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null) return;
            Assert.Ignore("GPU compute is not available here: device " + SystemInfo.graphicsDeviceType
                + ", compute shaders " + SystemInfo.supportsComputeShaders);
        }
    }
}
