using System.Collections.Generic;
using Hud.Core;
using Unity.InferenceEngine;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// Loads and compiles detector networks. Compiling is slow and the result never changes, so it
    /// outlives the detectors that use it.
    /// </summary>
    internal static class DetectorModels
    {
        private static readonly Dictionary<DetectorModel, Model> s_compiled =
            new Dictionary<DetectorModel, Model>();

        public static int Count => s_compiled.Count;

        /// <summary>The network ready to run on 0..1 textures, or null if its asset is missing.</summary>
        public static Model Get(DetectorModel model)
        {
            if (s_compiled.TryGetValue(model, out var compiled))
            {
                return compiled;
            }

            var asset = Resources.Load<ModelAsset>(model.Resource);
            if (asset == null)
            {
                return null;
            }

            compiled = Compile(asset, model.PixelScale);
            s_compiled.Add(model, compiled);
            return compiled;
        }

        // The textures give 0..1; a network that expects another range gets the scaling built in.
        private static Model Compile(ModelAsset asset, float pixelScale)
        {
            var source = ModelLoader.Load(asset);
            if (pixelScale == 1f)
            {
                return source;
            }

            var graph = new FunctionalGraph();
            var image = graph.AddInput(source, 0);
            return graph.Compile(Functional.Forward(source, image * pixelScale)[0]);
        }
    }
}
