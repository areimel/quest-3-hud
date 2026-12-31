using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Hud.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.TestTools;

namespace Hud.PlayTests
{
    /// <summary>
    /// The real detector on the still test photo, compared with what Ultralytics in Python finds in
    /// it, and the cache of compiled networks.
    /// </summary>
    public sealed class DetectorReferenceTests
    {
        const float DetectSeconds = 60f;
        const float BoxTolerance = 0.03f;
        const float ConfidenceTolerance = 0.15f;

        sealed class Pipeline : IDisposable
        {
            public readonly ObjectDetector Detector;
            public readonly StillCameraFeed Feed;

            public Pipeline(BackendType backend, DetectorModel model)
            {
                ScanBackends.Require(backend);
                Detector = new ObjectDetector(backend, model);
                Feed = new StillCameraFeed(() => Detector.IsIdle);
                Feed.Start();
            }

            /// <summary>Ticks, a frame at a time, until the detector finishes another frame.</summary>
            public IEnumerator NextResult()
            {
                int before = Detector.ResultId;
                float deadline = Time.realtimeSinceStartup + DetectSeconds;
                while (Detector.ResultId == before)
                {
                    Assert.IsNull(Feed.Problem);
                    Assert.IsNull(Detector.Problem);
                    Assert.Less(Time.realtimeSinceStartup, deadline, "No detection result in time.");
                    Feed.Tick(HudTime.Now);
                    if (Feed.IsReady) Detector.Tick(Feed.Frame);
                    if (Detector.ResultId == before) yield return null;
                }
            }

            public bool Finds(string label)
            {
                return Detector.Detections.Any(box => Detector.Label(box.ClassId) == label);
            }

            public void Dispose()
            {
                Detector.Dispose();
                Feed.Dispose();
            }
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator Yolo11n_MatchesThePythonBoxes(
            [ValueSource(typeof(ScanBackends), nameof(ScanBackends.All))] BackendType backend)
        {
            List<Detection> reference = Reference();
            Assert.IsTrue(reference.Any(box => box.Confidence >= 0.5f), "The reference has no confident box.");

            var pipeline = new Pipeline(backend, DetectorModel.Yolo11n);
            try
            {
                yield return pipeline.NextResult();

                var unused = new List<Detection>(pipeline.Detector.Detections);
                foreach (Detection box in unused) Debug.Log(Describe(box));

                foreach (Detection expected in reference.Where(box => box.Confidence >= 0.5f))
                {
                    int match = unused.FindIndex(box => Matches(box, expected));
                    Assert.GreaterOrEqual(match, 0, "No detection for " + Describe(expected));
                    unused.RemoveAt(match);
                }

                foreach (Detection box in pipeline.Detector.Detections)
                {
                    if (box.Confidence < 0.6f) continue;
                    Assert.IsTrue(reference.Any(other => other.ClassId == box.ClassId),
                        "Python does not find " + Describe(box));
                }
            }
            finally
            {
                pipeline.Dispose();
            }
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator ModelCache_IsKeyedByModel([Values(true, false)] bool yoloxFirst)
        {
            DetectorModel first = yoloxFirst ? DetectorModel.YoloxTiny : DetectorModel.Yolo11n;
            DetectorModel second = yoloxFirst ? DetectorModel.Yolo11n : DetectorModel.YoloxTiny;

            foreach (DetectorModel model in new[] { first, second })
            {
                var pipeline = new Pipeline(BackendType.CPU, model);
                try
                {
                    yield return pipeline.NextResult();
                    Assert.IsNull(pipeline.Detector.Problem);
                    Assert.IsTrue(pipeline.Finds("laptop"), "No laptop with " + model.Resource);
                }
                finally
                {
                    pipeline.Dispose();
                }
            }

            int compiled = ObjectDetector.CompiledCount;
            var again = new Pipeline(BackendType.CPU, second);
            try
            {
                yield return again.NextResult();
                Assert.AreEqual(compiled, ObjectDetector.CompiledCount);
            }
            finally
            {
                again.Dispose();
            }
        }

        static List<Detection> Reference()
        {
            string path = Application.dataPath + "/Hud/PlayTests/Data/yolo11n-reference.json";
            JObject json = JObject.Parse(File.ReadAllText(path));
            return json["boxes"].Select(box => new Detection
            {
                ClassId = (int)box["classId"],
                Confidence = (float)box["confidence"],
                X = (float)box["x"],
                Y = (float)box["y"],
                Width = (float)box["width"],
                Height = (float)box["height"]
            }).ToList();
        }

        static bool Matches(Detection box, Detection expected)
        {
            return box.ClassId == expected.ClassId
                && Mathf.Abs(box.X - expected.X) <= BoxTolerance
                && Mathf.Abs(box.Y - expected.Y) <= BoxTolerance
                && Mathf.Abs(box.Width - expected.Width) <= BoxTolerance
                && Mathf.Abs(box.Height - expected.Height) <= BoxTolerance
                && Mathf.Abs(box.Confidence - expected.Confidence) <= ConfidenceTolerance;
        }

        static string Describe(Detection box)
        {
            return string.Format("class {0} {1:0.00}: centre ({2:0.000}, {3:0.000}), size ({4:0.000}, {5:0.000})",
                box.ClassId, box.Confidence, box.X, box.Y, box.Width, box.Height);
        }
    }
}
