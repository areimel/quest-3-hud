using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>The camera the scan looks through.</summary>
    public interface ICameraFeed : IDisposable
    {
        bool IsReady { get; }          // a frame has arrived since Start
        string Problem { get; }        // wearer-facing reason, or null
        Texture Frame { get; }         // upright
        CameraView View { get; }
        void Start();
        void Stop();                   // safe to call twice
        void Tick(HudTime now);
        Texture2D Crop(Detection box); // caller destroys it; may be null
    }

    /// <summary>Finds objects in camera frames, a slice of work at a time.</summary>
    public interface IObjectDetector : IDisposable
    {
        string Problem { get; }
        int ResultId { get; }          // changes with every finished detection
        IReadOnlyList<Detection> Detections { get; }
        string Label(int classId);
        void Tick(Texture frame);      // one slice of work
    }

    /// <summary>The list of saved scans.</summary>
    public interface ICatalogPanel     // draws its own child of Rig.ToolPanel with FlatUi
    {
        void Show(Action onClosed);
        void Hide();                   // does not call onClosed
        void Redraw();
    }

    /// <summary>Everything scan mode depends on, gathered in one place so tests can pass fakes.</summary>
    public sealed class ScanSources
    {
        public ICameraFeed Feed;
        public IObjectDetector Detector;
        public ICatalogPanel Catalog;                        // null hides the Catalog button
        public Func<Detection, float> Distance;              // metres, 0 = unknown; called once per scan
        public Action<ScanResult, Texture2D, Action> Describe; // sets Status now, calls back on change; must encode the picture before returning
        public Func<ScanResult, Texture2D, bool> Save;       // null hides the Save button
        public Func<bool> TriggerHeld;

        public static ScanSources Create(HudApp app)
        {
            var detector = new ObjectDetector();
            var sources = new ScanSources
            {
                Detector = detector,
                Catalog = new CatalogPanel(app),
                Describe = app.Services.Get<DescriberService>().Describe,
                Save = app.Services.Get<CatalogService>().Save,
                TriggerHeld = () => app.Input.ScanHeld
            };
            if (Application.isMobilePlatform)
            {
                var camera = new QuestCameraFeed(() => detector.IsIdle, new DepthLocator());
                sources.Feed = camera;
                sources.Distance = camera.Distance;
            }
            // Off the headset there is no camera, so the editor and the scene tests scan a photo.
            else sources.Feed = new StillCameraFeed(() => detector.IsIdle);
            return sources;
        }
    }
}
