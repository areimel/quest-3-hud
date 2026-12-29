using System;
using System.Collections;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// Puts the widgets of a profile into their sections, keeps them ticking, and plays the entrance.
    /// One broken widget is logged once and hidden; it never takes the others down.
    /// </summary>
    public sealed class WidgetHost
    {
        const float DimmedAlpha = 0.1f;

        sealed class Entry
        {
            public WidgetBase Widget;
            public RectTransform Root;
            public string Name;
            public bool Failed;
        }

        readonly HudApp app;
        readonly List<Entry> entries = new List<Entry>();
        readonly List<SectionId> occupied = new List<SectionId>();
        bool dimmed;

        public WidgetHost(HudApp app) { this.app = app; }

        public int Count { get { return entries.Count; } }

        /// <summary>The sections showing at least one widget, in layout order.</summary>
        public IReadOnlyList<SectionId> Occupied { get { return occupied; } }

        // ---- Building --------------------------------------------------------------------

        /// <summary>Fills the sections from the active profile. Call <see cref="Clear"/> first.</summary>
        public void Build(Ui ui)
        {
            foreach (var spec in SectionLayout.All)
                if (!spec.OverlayOnly && BuildSection(ui, spec)) occupied.Add(spec.Id);
        }

        bool BuildSection(Ui ui, SectionSpec spec)
        {
            var placements = new List<WidgetPlacement>();
            var ids = new List<string>();
            var minSizes = new List<FlatRect>();
            foreach (var group in app.Active.GroupsIn(spec.Id))
            {
                for (int i = 0; i < group.Widgets.Count; i++)
                {
                    float width, height;
                    // Unknown widgets, and ones with no layout for this form, are skipped.
                    if (!WidgetRegistry.Fit(group.Widgets[i].Widget, spec.Form, out width, out height)) continue;
                    placements.Add(group.Widgets[i]);
                    ids.Add(group.Id + ":" + i);
                    minSizes.Add(new FlatRect(0f, 0f, width, height));
                }
            }

            int wanted = minSizes.Count;
            var rects = SectionFlow.Arrange(spec, minSizes);
            while (rects == null)
            {
                minSizes.RemoveAt(minSizes.Count - 1);
                rects = SectionFlow.Arrange(spec, minSizes);
            }
            if (rects.Length < wanted)
                Debug.LogWarning("[HUD] " + spec.Id + " in profile '" + app.Active.Id + "' has room for "
                    + rects.Length + " of its " + wanted + " widgets.");

            int before = entries.Count;
            for (int i = 0; i < rects.Length; i++) BuildWidget(ui, spec, rects[i], placements[i], ids[i]);
            return entries.Count > before;
        }

        void BuildWidget(Ui ui, SectionSpec spec, FlatRect rect, WidgetPlacement placement, string placementId)
        {
            var root = Ui.Node(app.Rig.Section(spec.Id), "Widget " + placementId);
            root.sizeDelta = new Vector2(rect.Width, rect.Height);
            root.anchoredPosition = new Vector2(rect.X - spec.Rect.X, rect.Y - spec.Rect.Y);

            var definition = WidgetRegistry.Find(placement.Widget);
            var widget = definition.Create();
            try
            {
                var content = ui.Panel(root);
                widget.Attach(new WidgetContext
                {
                    App = app, Ui = ui, Section = spec.Id, Anchor = spec.Anchor, Size = definition.FormIn(spec.Form), Rect = rect,
                    ContentSize = content.rect.size, Placement = placement, PlacementId = placementId
                }, content);
                entries.Add(new Entry { Widget = widget, Root = root, Name = placement.Widget });
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Dispose(widget);
                root.SetParent(null, false);
                UnityEngine.Object.Destroy(root.gameObject);
            }
        }

        /// <summary>Disposes every widget and empties every section.</summary>
        public void Clear()
        {
            app.StopAllCoroutines();
            foreach (var entry in entries) Dispose(entry.Widget);
            entries.Clear();
            occupied.Clear();
            foreach (var spec in SectionLayout.All) Ui.Clear(app.Rig.Section(spec.Id));
        }

        /// <summary>Disposes every widget but leaves its objects, for when the app is going away.</summary>
        public void Dispose()
        {
            foreach (var entry in entries) Dispose(entry.Widget);
            entries.Clear();
        }

        static void Dispose(WidgetBase widget)
        {
            try { widget.Detach(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        // ---- Running ---------------------------------------------------------------------

        public void Frame(HudTime now)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Failed) continue;
                try { entries[i].Widget.Frame(now); }
                catch (Exception e) { Disable(entries[i], e); }
            }
        }

        public void Tick(HudTime now)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Failed) continue;
                try { entries[i].Widget.Tick(now); }
                catch (Exception e) { Disable(entries[i], e); }
            }
        }

        /// <summary>Hidden rather than left as it was: a stopped clock would be believed.</summary>
        static void Disable(Entry entry, Exception e)
        {
            entry.Failed = true;
            Debug.LogError("[HUD] The " + entry.Name + " widget failed and has been switched off.");
            Debug.LogException(e);
            if (entry.Root != null) entry.Root.gameObject.SetActive(false);
        }

        // ---- Appearing -------------------------------------------------------------------

        /// <summary>Shows the frame and sections, with the theme's entrance if asked for and allowed.</summary>
        public void Reveal(ThemeTokens theme, bool animate)
        {
            bool play = animate && !dimmed && app.State.EffectsEnabled && theme.EnterSeconds > 0f;
            FrameGroup.alpha = play ? 0f : 1f;
            SetSectionAlpha(play ? 0f : RestingAlpha);
            if (play) app.StartCoroutine(Enter(theme.EnterSeconds, theme.EnterStaggerSeconds));
        }

        /// <summary>
        /// Fades the widgets right back and stops them taking the ray, so edit-mode overlays are
        /// readable and pressable on top of them. The section canvases outlive rebuilds, so it lasts.
        /// </summary>
        public void SetDimmed(bool value)
        {
            dimmed = value;
            app.StopAllCoroutines();
            FrameGroup.alpha = 1f;
            SetSectionAlpha(RestingAlpha);
            foreach (var spec in SectionLayout.All)
            {
                var group = Group(spec.Id);
                group.interactable = !value;
                group.blocksRaycasts = !value;
            }
        }

        /// <summary>The frame fades in first, then the sections one after another.</summary>
        IEnumerator Enter(float seconds, float stagger)
        {
            float start = Time.unscaledTime;
            float total = 2f * seconds + Mathf.Max(0, occupied.Count - 1) * stagger;
            float elapsed = 0f;
            while (elapsed < total)
            {
                elapsed = Time.unscaledTime - start;
                FrameGroup.alpha = Mathf.Clamp01(elapsed / seconds);
                for (int i = 0; i < occupied.Count; i++)
                    Group(occupied[i]).alpha = Mathf.Clamp01((elapsed - seconds - i * stagger) / seconds);
                yield return null;
            }
            SetSectionAlpha(RestingAlpha);
        }

        float RestingAlpha { get { return dimmed ? DimmedAlpha : 1f; } }

        CanvasGroup FrameGroup { get { return app.Rig.Frame.GetComponent<CanvasGroup>(); } }

        CanvasGroup Group(SectionId id) { return app.Rig.Section(id).GetComponent<CanvasGroup>(); }

        void SetSectionAlpha(float alpha)
        {
            foreach (var spec in SectionLayout.All) Group(spec.Id).alpha = alpha;
        }
    }
}
