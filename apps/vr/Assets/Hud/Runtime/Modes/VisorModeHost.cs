using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// Runs the current visor mode: switches between modes, suspends the mode in edit mode and during an
    /// alert, and falls back to the first mode if one throws, so a broken mode never takes the HUD down.
    /// </summary>
    public sealed class VisorModeHost : IDisposable
    {
        readonly HudApp app;
        readonly IVisorMode[] modes;
        readonly string[] ids, names;
        bool suspended;

        public IVisorMode Current { get; private set; }

        /// <summary>The registered modes' ids, in the order they are cycled.</summary>
        public IReadOnlyList<string> Ids { get { return ids; } }
        /// <summary>Their names, in the same order.</summary>
        public IReadOnlyList<string> Names { get { return names; } }

        public VisorModeHost(HudApp app)
        {
            this.app = app;
            modes = VisorModeRegistry.CreateAll();
            ids = new string[modes.Length];
            names = new string[modes.Length];
            for (int i = 0; i < modes.Length; i++)
            {
                ids[i] = modes[i].Id;
                names[i] = modes[i].Name;
            }

            Current = modes[0];
            Start();
            app.Rebuilt += OnRebuilt;
        }

        /// <summary>Moves to the next mode. Ignored in edit mode.</summary>
        public void Next()
        {
            if (app.Edit.IsActive) return;
            Set(VisorModeRules.Next(ids, Current.Id));
        }

        /// <summary>Switches to a registered mode. An unknown id gives the first one.</summary>
        public void Set(string id)
        {
            Set(modes[Mathf.Max(0, Array.IndexOf(ids, id))]);
        }

        /// <summary>Switches to this mode object, which need not be a registered one.</summary>
        public void Set(IVisorMode mode)
        {
            if (mode == Current) return;
            TryExit(Current);
            var from = Current.Id;
            Current = mode;
            // Before the mode starts, so the log has the switch ahead of what follows from it.
            app.Events.Publish(new ModeChanged(from, mode.Id));
            if (Start()) app.Alerts.Notify(mode.Name);
        }

        public void Tick(HudTime now)
        {
            ApplySuspension();
            if (suspended) return;
            try { Current.Tick(now); }
            catch (Exception e) { Fail(e); }
        }

        public void Dispose()
        {
            app.Rebuilt -= OnRebuilt;
            TryExit(Current);
        }

        void OnRebuilt()
        {
            if (!suspended) Redraw();
        }

        /// <summary>Enters the current mode. False if it failed.</summary>
        bool Start()
        {
            suspended = true;
            try { Current.Enter(app); }
            catch (Exception e)
            {
                Fail(e);
                return false;
            }
            return ApplySuspension();
        }

        /// <summary>Tells the mode when it must hide or may come back. False if it failed.</summary>
        bool ApplySuspension()
        {
            bool wanted = VisorModeRules.Suspended(app.Edit.IsActive, app.Alerts.IsAlerting);
            if (wanted == suspended) return true;
            suspended = wanted;
            app.Events.Publish(new ModeSuspended(Current.Id, wanted, app.Edit.IsActive, app.Alerts.IsAlerting));
            try { Current.SetSuspended(wanted); }
            catch (Exception e)
            {
                Fail(e);
                return false;
            }
            return wanted || Redraw();
        }

        bool Redraw()
        {
            try { Current.Redraw(); }
            catch (Exception e)
            {
                Fail(e);
                return false;
            }
            return true;
        }

        /// <summary>Drops a mode that threw and returns to the first. If the first one throws, only logs.</summary>
        void Fail(Exception e)
        {
            HudLog.Error("mode", e);
            var failed = Current;
            app.Events.Publish(new ModeFailed(failed.Id, e.GetType().Name));
            if (failed == modes[0]) return;
            TryExit(failed);
            Current = modes[0];
            Start();
            app.Alerts.Notify(failed.Name + " mode stopped working.");
        }

        static void TryExit(IVisorMode mode)
        {
            try { mode.Exit(); }
            catch (Exception e) { HudLog.Error("mode", e); }
        }
    }
}
