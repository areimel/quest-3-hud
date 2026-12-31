using System;
using Hud.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Meta;
using Object = UnityEngine.Object;

namespace Hud
{
    /// <summary>
    /// The headset's passthrough camera, read as CPU images. A new image is fetched only when the
    /// detector is idle, so the one behind its latest result stays available.
    /// </summary>
    public sealed class QuestCameraFeed : ICameraFeed
    {
        const long AcquireMs = 100;       // each failed try logs a warning
        const long NoImageMs = 5000;
        const long GapMs = 500;
        const float FallbackFov = 70f;
        const string Refused = "Camera access was refused. Allow it in the headset's settings.";
        const string Unavailable = "The camera is not available.";

        readonly Func<bool> detectorIdle;
        readonly DepthLocator depth;
        readonly FramePair frames = new FramePair();

        ARCameraManager manager;
        CameraLens lens;
        bool hasLens;
        bool running;
        bool cameraOpen;
        bool restarted;
        bool converting;
        bool askedPermissions;
        XRCpuImage.AsyncConversion conversion;
        int pendingWidth, pendingHeight;
        Pose pendingHead;
        long lastTickMs, lastTryMs, waitingSinceMs;

        public QuestCameraFeed(Func<bool> detectorIdle, DepthLocator depth = null)
        {
            this.detectorIdle = detectorIdle;
            this.depth = depth;
        }

        public bool IsReady { get; private set; }

        public string Problem { get; private set; }

        public Texture Frame { get { return frames.Current; } }

        public CameraView View { get { return hasLens ? lens.View : default(CameraView); } }

#if UNITY_ANDROID && !UNITY_EDITOR
        /// <summary>Once permitted, the package would otherwise open the camera when the scene loads.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void KeepCameraOffAtLaunch() { SetImageSupport(false); }
#endif

        static void SetImageSupport(bool value)
        {
            OpenXRSettings settings = OpenXRSettings.Instance;
            ARCameraFeature feature = settings != null ? settings.GetFeature<ARCameraFeature>() : null;
            if (feature != null) feature.cameraImageSupportEnabled = value;
            else HudLog.Warn("camera", "The Meta camera feature is missing.");
        }

        public void Start()
        {
            Problem = null;
            IsReady = false;
            running = true;
            restarted = false;
            lastTickMs = lastTryMs = waitingSinceMs = 0;

            manager = Object.FindAnyObjectByType<ARCameraManager>();
            if (manager == null)
            {
                Problem = Unavailable;
                Report("problem");
                return;
            }
            // Once only: Start follows every alert and edit session, and a refusal should stand.
            if (askedPermissions) return;
            askedPermissions = true;
            ScanPermissions.RequestAll(depth != null);
        }

        public void Tick(HudTime now)
        {
            if (!running || manager == null) return;

            // A long gap means a readout or the system was in front; what is held is out of date.
            // A clock stepped backwards would otherwise stop images being fetched until it caught up.
            if (lastTickMs == 0 || now.UtcMs - lastTickMs > GapMs || now.UtcMs < lastTickMs)
            {
                IsReady = false;
                DropConversion();
                restarted = false;
                waitingSinceMs = now.UtcMs;
                lastTryMs = 0;
            }
            lastTickMs = now.UtcMs;

            if (!cameraOpen)
            {
                Open(now);
                return;
            }

            depth?.Tick();
            if (converting) FinishConversion(now);

            bool wanted = !IsReady || detectorIdle();
            if (!wanted)
            {
                waitingSinceMs = now.UtcMs;
                return;
            }
            if (!converting && now.UtcMs - lastTryMs >= AcquireMs)
            {
                lastTryMs = now.UtcMs;
                Acquire();
            }
            CheckForSilence(now);
        }

        void Open(HudTime now)
        {
            if (ScanPermissions.Has(ScanPermissions.Camera))
            {
                Problem = null;
                Restart(true);
                cameraOpen = true;
                waitingSinceMs = now.UtcMs;
            }
            else if (ScanPermissions.Answered && Problem != Refused)
            {
                Problem = Refused;
                Report("denied");
            }
        }

        /// <summary>
        /// Stops and starts the camera manager, which is when the package opens or closes the camera.
        /// The setting is changed in between, while the subsystem is not running.
        /// </summary>
        void Restart(bool imageSupport)
        {
            manager.enabled = false;
            SetImageSupport(imageSupport);
            manager.enabled = true;
        }

        void CheckForSilence(HudTime now)
        {
            if (now.UtcMs - waitingSinceMs < NoImageMs) return;
            waitingSinceMs = now.UtcMs;
            if (restarted)
            {
                if (Problem == null) Report("problem");
                Problem = Unavailable;
                return;
            }
            restarted = true;
            DropConversion();
            Restart(true);
            Report("restarted");
        }

        void Acquire()
        {
            if (!manager.TryAcquireLatestCpuImage(out XRCpuImage image)) return;
            using (image)
            {
                if (!hasLens) ReadLens(image.width, image.height);
                pendingWidth = image.width;
                pendingHeight = image.height;
                pendingHead = new Pose(manager.transform.position, manager.transform.rotation);
                // MirrorX reverses the rows, which makes the image upright in a texture.
                conversion = image.ConvertAsync(new XRCpuImage.ConversionParams(image, TextureFormat.RGBA32,
                    XRCpuImage.Transformation.MirrorX));
                converting = true;
            }
        }

        void FinishConversion(HudTime now)
        {
            XRCpuImage.AsyncConversionStatus status = conversion.status;
            if (!status.IsDone()) return;

            if (!status.IsError())
            {
                Texture2D texture = frames.Next(pendingWidth, pendingHeight);
                texture.LoadRawTextureData(conversion.GetData<byte>());
                texture.Apply(false);
                frames.Swap(pendingHead);
                IsReady = true;
                Problem = null;
                restarted = false;
                waitingSinceMs = now.UtcMs;
            }
            DropConversion();
        }

        void DropConversion()
        {
            if (!converting) return;
            conversion.Dispose();
            converting = false;
        }

        void ReadLens(int width, int height)
        {
            Pose pose = QuestLensPose.HeadFromCamera();
            if (manager.TryGetIntrinsics(out XRCameraIntrinsics k) && k.resolution.x > 0 && k.focalLength.x > 0f && k.focalLength.y > 0f)
            {
                lens = CameraLens.From(k.focalLength, k.principalPoint, k.resolution, width, height, pose);
                HudLog.Info("camera", $"Camera: image {width}x{height}, calibrated {k.resolution}, focal {k.focalLength}, " +
                    $"centre {k.principalPoint}, position {pose.position.ToString("F4")}, rotation {pose.rotation.eulerAngles}");
            }
            else
            {
                float focal = width * 0.5f / Mathf.Tan(FallbackFov * 0.5f * Mathf.Deg2Rad);
                lens = CameraLens.From(new Vector2(focal, focal), new Vector2(width / 2f, height / 2f),
                    new Vector2Int(width, height), width, height, pose);
                HudLog.Warn("camera", $"Camera intrinsics not available; assuming {FallbackFov} degrees across.");
            }
            hasLens = true;
            Report("opened", width, height);
        }

        static void Report(string state, int width = 0, int height = 0)
        {
            HudApp.Instance?.Events?.Publish(new CameraChanged(state, width, height));
        }

        public Texture2D Crop(Detection box)
        {
            return frames.Crop(frames.Result(detectorIdle()), box);
        }

        /// <summary>Metres from the head to what is at the box's centre; 0 if unknown.</summary>
        public float Distance(Detection box)
        {
            int index = frames.Result(detectorIdle());
            if (depth == null || index < 0 || !hasLens) return 0f;

            Pose head = frames.Head(index);
            var ray = new Ray(head.position + head.rotation * lens.HeadFromCamera.position,
                head.rotation * lens.HeadDirection(box.X, box.Y));
            return depth.Distance(ray, head.position);
        }

        /// <summary>
        /// Stops fetching images. The camera stays open, because closing it restarts passthrough, which
        /// may flash; <see cref="Dispose"/> closes it.
        /// </summary>
        public void Stop()
        {
            running = false;
            IsReady = false;
            DropConversion();
            depth?.Stop();
        }

        public void Dispose()
        {
            Stop();
            // Passthrough comes back without the camera.
            if (cameraOpen && manager != null) Restart(false);
            cameraOpen = false;
            frames.Dispose();
        }
    }
}
