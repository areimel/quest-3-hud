using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>A stand-in camera for the editor and tests: the same photo, over and over.</summary>
    public sealed class StillCameraFeed : ICameraFeed
    {
        const string PhotoPath = "hud/scan/test-photo";
        // The photo's own size. The import may round the texture to powers of two.
        const int PhotoWidth = 1280, PhotoHeight = 960;
        const float HorizontalFov = 70f;
        const long FrameMs = 200;

        readonly Func<bool> detectorIdle;
        readonly FramePair frames = new FramePair();
        bool running;
        long lastSwapMs;

        public StillCameraFeed(Func<bool> detectorIdle)
        {
            this.detectorIdle = detectorIdle;
        }

        public bool IsReady { get; private set; }

        public string Problem { get; private set; }

        public Texture Frame { get { return frames.Current; } }

        public CameraView View
        {
            get
            {
                float halfTangent = Mathf.Tan(HorizontalFov * 0.5f * Mathf.Deg2Rad) * PhotoHeight / PhotoWidth;
                return new CameraView(HorizontalFov, 2f * Mathf.Atan(halfTangent) * Mathf.Rad2Deg);
            }
        }

        public void Start()
        {
            Problem = null;
            IsReady = false;
            running = true;
            if (frames.Current != null) return;

            var photo = Resources.Load<Texture2D>(PhotoPath);
            if (photo == null)
            {
                Problem = "The test photo is missing.";
                return;
            }
            for (int i = 0; i < 2; i++)
            {
                FramePair.Copy(photo, frames.Next(PhotoWidth, PhotoHeight), Vector2.one, Vector2.zero);
                frames.Swap(Pose.identity);
            }
        }

        public void Stop()
        {
            running = false;
            IsReady = false;
        }

        public void Tick(HudTime now)
        {
            if (!running || frames.Current == null) return;
            if (IsReady && (now.UtcMs - lastSwapMs < FrameMs || !detectorIdle())) return;

            // Both textures already hold the photo, so a swap is a new frame.
            frames.Swap(Pose.identity);
            lastSwapMs = now.UtcMs;
            IsReady = true;
        }

        public Texture2D Crop(Detection box)
        {
            return frames.Crop(frames.Result(detectorIdle()), box);
        }

        public void Dispose()
        {
            Stop();
            frames.Dispose();
        }
    }
}
