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
            if (SystemInfo.supportsComputeShaders && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null) return;
            Assert.Ignore("GPU compute is not available here: device " + SystemInfo.graphicsDeviceType
                + ", compute shaders " + SystemInfo.supportsComputeShaders);
        }
    }
}
