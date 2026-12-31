#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hud.Core;
using Newtonsoft.Json;
using NUnit.Framework;
using Unity.InferenceEngine;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>
    /// The real detector on rendered pictures of 3D models of everyday items, on each backend.
    /// The models are listed in Models/models.json.
    /// </summary>
    public sealed class ScanSimulatedTests
    {
        const string ModelFolder = "Assets/Hud/PlayTests/Models";
        const string ShotFolder = "Logs/shots";
        const float DetectSeconds = 60f;

        /// <summary>
        /// Ids of the models whose expected label must be found; the first run (2026-12-31) recognised all
        /// six on both backends. A model added to models.json is only logged until its id is added here.
        /// </summary>
        static readonly HashSet<string> Recognised = new HashSet<string>
        {
            "potted-plant", "chair", "laptop", "tv", "clock", "vase"
        };

        public sealed class ModelCase
        {
            [JsonProperty("id")] public string Id;
            [JsonProperty("label")] public string ExpectedLabel;
            [JsonProperty("file")] public string File;

            public override string ToString() { return Id; }
        }

        /// <summary>One empty case when there is no list, so that the test shows as ignored, not broken.</summary>
        static ModelCase[] Models()
        {
            string path = Path.Combine(Application.dataPath, "Hud/PlayTests/Models/models.json");
            ModelCase[] models = System.IO.File.Exists(path)
                ? JsonConvert.DeserializeObject<ModelCase[]>(System.IO.File.ReadAllText(path))
                : null;
            return models != null && models.Length > 0 ? models : new[] { new ModelCase { Id = "no-models" } };
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator DetectsARenderedModel(
            [ValueSource(nameof(Models))] ModelCase item,
            [ValueSource(typeof(ScanBackends), nameof(ScanBackends.All))] BackendType backend)
        {
            if (item.File == null) Assert.Ignore("No models: " + ModelFolder + "/models.json is missing or empty.");
            ScanBackends.Require(backend);

            string assetPath = ModelFolder + "/" + item.File;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            Assert.IsNotNull(model, "No model at " + assetPath);

            var detector = new ObjectDetector(backend);
            var feed = new RenderedCameraFeed(model, () => detector.IsIdle, ColourTexture(assetPath));
            try
            {
                feed.Start();
                Assert.IsNull(feed.Problem);
                Directory.CreateDirectory(ShotFolder);
                System.IO.File.WriteAllBytes(Path.Combine(ShotFolder, "scan-sim-" + item.Id + ".png"), feed.Png());

                int before = detector.ResultId;
                float deadline = Time.realtimeSinceStartup + DetectSeconds;
                while (detector.ResultId == before)
                {
                    Assert.IsNull(feed.Problem);
                    Assert.IsNull(detector.Problem);
                    Assert.Less(Time.realtimeSinceStartup, deadline, "No detection result in time.");
                    feed.Tick(HudTime.Now);
                    if (feed.IsReady) detector.Tick(feed.Frame);
                    if (detector.ResultId == before) yield return null;
                }

                bool found = false;
                string run = item.Id + " on " + backend;
                Debug.Log(run + ": detections " + detector.Detections.Count);
                foreach (Detection box in detector.Detections)
                {
                    string label = detector.Label(box.ClassId);
                    Debug.Log(string.Format("{0}: {1} {2:0.00}", run, label, box.Confidence));
                    Assert.That(box.X, Is.InRange(0f, 1f), label + " centre x");
                    Assert.That(box.Y, Is.InRange(0f, 1f), label + " centre y");
                    found |= label == item.ExpectedLabel;
                }

                if (Recognised.Contains(item.Id))
                    Assert.IsTrue(found, run + ": expected a " + item.ExpectedLabel + ".");
                else
                    Debug.Log(string.Format("{0}: expected {1} {2} (recorded, not asserted)",
                        run, item.ExpectedLabel, found ? "found" : "NOT found"));
            }
            finally
            {
                detector.Dispose();
                feed.Dispose();
            }
        }

        /// <summary>
        /// The colour texture in the model's folder, for an import that lost the link to it: the only texture,
        /// or the only one named as a colour map. Null if that is not clear.
        /// </summary>
        static Texture ColourTexture(string assetPath)
        {
            string folder = assetPath.Substring(0, assetPath.LastIndexOf('/'));
            if (folder == ModelFolder) return null; // textures there could belong to any model

            var all = new List<string>();
            var named = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string name = Path.GetFileNameWithoutExtension(path);
                all.Add(path);
                foreach (string hint in new[] { "basecolor", "base_color", "albedo", "diff", "color", "colour" })
                {
                    if (name.IndexOf(hint, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    named.Add(path);
                    break;
                }
            }

            string chosen = named.Count == 1 ? named[0] : all.Count == 1 ? all[0] : null;
            return chosen == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(chosen);
        }
    }
}
#endif
