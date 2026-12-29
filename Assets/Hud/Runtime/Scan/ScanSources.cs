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
            // The camera, detector, catalog and describer are connected here.
            return new ScanSources { TriggerHeld = () => app.Input.ScanHeld };
        }
    }
}
