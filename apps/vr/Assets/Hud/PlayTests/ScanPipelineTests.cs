using System;
using System.Collections;
using System.IO;
using Hud.Core;
using NUnit.Framework;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Hud.PlayTests
{
    /// <summary>
    /// The real detector on the still test photo, without the scene, driven as the Scan mode drives it.
    /// Run on the CPU and on GPU compute, which the headset uses. On the CPU a pass may take many seconds.
    /// </summary>
    public sealed class ScanPipelineTests
    {
        const string ShotFolder = "Logs/shots";
        const float DetectSeconds = 60f;
        const int CropMaxSide = 512;

        sealed class Pipeline : IDisposable
        {
            public readonly ObjectDetector Detector;
            public readonly StillCameraFeed Feed;

            public Pipeline(BackendType backend)
            {
                ScanBackends.Require(backend);
                Detector = new ObjectDetector(backend);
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

            public void Dispose()
            {
                Detector.Dispose();
                Feed.Dispose();
            }
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator FindsTheObjectsInThePhoto(
            [ValueSource(typeof(ScanBackends), nameof(ScanBackends.All))] BackendType backend)
        {
            var pipeline = new Pipeline(backend);
            try
            {
                yield return pipeline.NextResult();

                bool found = false;
                Debug.Log("Detections: " + pipeline.Detector.Detections.Count);
                foreach (Detection box in pipeline.Detector.Detections)
                {
                    string label = pipeline.Detector.Label(box.ClassId);
                    Debug.Log(string.Format("{0} {1:0.00}: centre ({2:0.000}, {3:0.000}), size ({4:0.000}, {5:0.000})",
                        label, box.Confidence, box.X, box.Y, box.Width, box.Height));
                    Assert.That(box.X, Is.InRange(0f, 1f), label + " centre x");
                    Assert.That(box.Y, Is.InRange(0f, 1f), label + " centre y");
                    found |= label == "laptop" || label == "cup";
                }

                Assert.IsTrue(found, "The photo has a laptop and a cup.");
            }
            finally
            {
                pipeline.Dispose();
            }
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator KeepsDetectingAndSurvivesARestart(
            [ValueSource(typeof(ScanBackends), nameof(ScanBackends.All))] BackendType backend)
        {
            var pipeline = new Pipeline(backend);
            try
            {
                yield return pipeline.NextResult();
                yield return pipeline.NextResult();

                pipeline.Feed.Stop();
                pipeline.Feed.Stop();
                Assert.IsFalse(pipeline.Feed.IsReady);
                yield return null;
                pipeline.Feed.Start();
                yield return pipeline.NextResult();
            }
            finally
            {
                pipeline.Dispose();
            }
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator CropsTheBestDetection(
            [ValueSource(typeof(ScanBackends), nameof(ScanBackends.All))] BackendType backend)
        {
            var pipeline = new Pipeline(backend);
            Texture2D crop = null;
            try
            {
                yield return pipeline.NextResult();
                Assert.Greater(pipeline.Detector.Detections.Count, 0);

                // Best first. Cropped before the feed is ticked again, as the frame behind the result.
                Detection best = pipeline.Detector.Detections[0];
                crop = pipeline.Feed.Crop(best);
                Assert.IsNotNull(crop);
                Assert.LessOrEqual(Mathf.Max(crop.width, crop.height), CropMaxSide);

                if (backend == BackendType.CPU)
                {
                    Directory.CreateDirectory(ShotFolder);
                    File.WriteAllBytes(Path.Combine(ShotFolder, "scan-crop.png"), crop.EncodeToPNG());
                }
                Debug.Log(string.Format("Cropped {0}: {1} x {2}",
                    pipeline.Detector.Label(best.ClassId), crop.width, crop.height));
            }
            finally
            {
                if (crop != null) Object.Destroy(crop);
                pipeline.Dispose();
            }
        }

        [Test]
        public void ATiltedLensAgreesWithTheToolPlane()
        {
            var lens = new CameraLens
            {
                Focal = new Vector2(0.7f, 0.93f),
                Centre = new Vector2(0.5f, 0.5f),
                HeadFromCamera = new Pose(Vector3.zero, Quaternion.Euler(11f, 0f, 0f))
            };
            CameraView view = lens.View;
            Assert.AreEqual(-11f, view.PitchDegrees, 0.01f);

            float x, y;
            ToolPlane.Aim(view, out x, out y);
            Vector3 direction = lens.HeadDirection(x, y);
            Assert.AreEqual(ToolPlane.PitchDegrees, Mathf.Asin(direction.y) * Mathf.Rad2Deg, 0.1f);
        }

        [UnityTest]
        public IEnumerator DepthIsUnknownWithoutAHeadset()
        {
            var depth = new DepthLocator();
            try
            {
                depth.Tick();
                yield return null;
                depth.Tick();
                Assert.AreEqual(0f, depth.Distance(new Ray(Vector3.zero, Vector3.forward), Vector3.zero));
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                depth.Stop();
            }
        }
    }
}
