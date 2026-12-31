using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Hud.PlayTests
{
    /// <summary>
    /// Stands in for the camera, detector, describer and catalog store of the Scan mode. The camera
    /// picture has a solid block exactly where each detection is, so a screenshot shows whether the
    /// brackets land on the objects.
    /// </summary>
    internal sealed class ScanFakes
    {
        public readonly FakeFeed Feed;
        public readonly FakeDetector Detector = new FakeDetector();
        public bool TriggerHeld;
        public int SaveCount;

        public ScanFakes()
        {
            Feed = new FakeFeed(Detector.Detections);
        }

        public ScanMode CreateMode()
        {
            return new ScanMode(app => new ScanSources
            {
                Feed = Feed,
                Detector = Detector,
                Distance = box => 0.6f,
                Describe = Describe,
                Save = (result, crop) => { SaveCount++; return true; },
                TriggerHeld = () => TriggerHeld
            });
        }

        static void Describe(ScanResult result, Texture2D crop, Action changed)
        {
            result.Description = new ScanDescription
            {
                Name = "Ceramic coffee mug",
                Category = "Kitchenware",
                Summary = "A glazed ceramic mug with a single handle, used for hot drinks. The thick wall "
                    + "keeps the contents warm for a while, and the wide base makes it hard to knock over.",
                Details = new List<string>
                {
                    "Holds about 350 ml",
                    "Usually safe for dishwashers and microwaves",
                    "Fired at over 1000 degrees Celsius"
                }
            };
            result.Status = DescribeStatus.Done;
            changed();
        }

        /// <summary>
        /// Hangs the camera picture behind the HUD, filling exactly the camera's field of view as seen
        /// from the head. The caller destroys it.
        /// </summary>
        public GameObject CreateBackdrop(HudApp app)
        {
            const float distance = 3f, metresPerUnit = 0.001f;
            var go = new GameObject("Camera backdrop", typeof(RectTransform), typeof(Canvas));
            go.layer = app.Rig.ToolLayer.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(app.Rig.ToolLayer.parent, false);

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = -100;

            var view = Feed.View;
            float width = 2f * distance * Mathf.Tan(view.HorizontalFov * Mathf.Deg2Rad / 2f);
            float height = 2f * distance * Mathf.Tan(view.VerticalFov * Mathf.Deg2Rad / 2f);
            rect.sizeDelta = new Vector2(width, height) / metresPerUnit;
            rect.localScale = Vector3.one * metresPerUnit;
            rect.localPosition = new Vector3(0f, 0f, distance);
            rect.localRotation = Quaternion.identity;

            var picture = new GameObject("Picture", typeof(RectTransform), typeof(RawImage));
            picture.layer = go.layer;
            var pictureRect = (RectTransform)picture.transform;
            pictureRect.SetParent(rect, false);
            pictureRect.anchorMin = Vector2.zero;
            pictureRect.anchorMax = Vector2.one;
            pictureRect.offsetMin = pictureRect.offsetMax = Vector2.zero;
            var image = picture.GetComponent<RawImage>();
            image.texture = Feed.Frame;
            image.raycastTarget = false;
            return go;
        }
    }

    internal sealed class FakeFeed : ICameraFeed
    {
        const int Width = 1024, Height = 768;
        readonly Texture2D picture;

        public bool Running;

        public FakeFeed(IReadOnlyList<Detection> blocks)
        {
            picture = Paint(blocks);
        }

        public bool IsReady { get { return Running; } }
        public string Problem { get { return null; } }
        public Texture Frame { get { return picture; } }
        public CameraView View { get { return new CameraView(70f, 55f); } }

        public void Start() { Running = true; }
        public void Stop() { Running = false; }
        public void Tick(HudTime now) { }
        public Texture2D Crop(Detection box) { return new Texture2D(8, 8, TextureFormat.RGB24, false); }

        public void Dispose()
        {
            Running = false;
            if (picture != null) UnityEngine.Object.Destroy(picture);
        }

        /// <summary>Image y points down and texture rows go up, so rows are flipped.</summary>
        static Texture2D Paint(IReadOnlyList<Detection> blocks)
        {
            var colours = new[]
            {
                new Color32(190, 60, 50, 255), new Color32(50, 90, 180, 255), new Color32(60, 140, 70, 255)
            };
            var pixels = new Color32[Width * Height];
            var grey = new Color32(120, 120, 120, 255);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = grey;

            for (int b = 0; b < blocks.Count; b++)
            {
                var box = blocks[b];
                int left = Mathf.Clamp(Mathf.RoundToInt((box.X - box.Width / 2f) * Width), 0, Width);
                int right = Mathf.Clamp(Mathf.RoundToInt((box.X + box.Width / 2f) * Width), 0, Width);
                int bottom = Mathf.Clamp(Mathf.RoundToInt((1f - box.Y - box.Height / 2f) * Height), 0, Height);
                int top = Mathf.Clamp(Mathf.RoundToInt((1f - box.Y + box.Height / 2f) * Height), 0, Height);
                for (int y = bottom; y < top; y++)
                    for (int x = left; x < right; x++)
                        pixels[y * Width + x] = colours[b % colours.Length];
            }

            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }
    }

    internal sealed class FakeDetector : IObjectDetector
    {
        static readonly string[] Labels = { "cup", "book", "potted plant" };

        /// <summary>What every pass finds; a test may change it.</summary>
        public readonly List<Detection> Boxes = new List<Detection>
        {
            new Detection { ClassId = 0, X = 0.5f, Y = 0.652f, Width = 0.16f, Height = 0.22f, Confidence = 0.87f },
            new Detection { ClassId = 1, X = 0.25f, Y = 0.55f, Width = 0.2f, Height = 0.15f, Confidence = 0.7f },
            new Detection { ClassId = 2, X = 0.78f, Y = 0.6f, Width = 0.14f, Height = 0.3f, Confidence = 0.64f }
        };

        public string Problem { get { return null; } }
        public int ResultId { get; private set; }
        public IReadOnlyList<Detection> Detections { get { return Boxes; } }
        public string Label(int classId) { return Labels[classId]; }
        public Texture ResultFrame { get; private set; }
        public void Tick(Texture frame) { ResultFrame = frame; ResultId++; }
        public void Dispose() { }
    }
}
