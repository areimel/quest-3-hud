using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>What a widget is given when it is placed in a section.</summary>
    public sealed class WidgetContext
    {
        public HudApp App;
        public Ui Ui;
        public SectionId Section;
        /// <summary>The edge the section hugs, for aligning content towards it.</summary>
        public SectionAnchor Anchor;
        /// <summary>The section's form: corner, edge or strip.</summary>
        public SlotSize Size;
        /// <summary>This widget's place on the visor plane, in canvas units.</summary>
        public FlatRect Rect;
        /// <summary>Group id and position in the group; the same across rebuilds.</summary>
        public string PlacementId;
        /// <summary>Usable area inside the panel padding, in canvas units (millimetres at 1 m).</summary>
        public Vector2 ContentSize;
        public WidgetPlacement Placement;

        public AppState State { get { return App.State; } }
        public T Service<T>() where T : class, IHudService { return App.Services.Get<T>(); }

        /// <summary>Call after changing shared content in <see cref="State"/>.</summary>
        public void SaveState() { App.MarkStateDirty(); }

        /// <summary>Stores a per-placement view option in the active profile.</summary>
        public void SetOption(string key, string value)
        {
            Placement.Options[key] = value;
            App.SaveActiveProfile();
        }
    }

    /// <summary>
    /// Base class for every HUD widget. A widget is one file: derive from this, build the UI with
    /// <see cref="Ui"/> in <see cref="Build"/>, refresh it in <see cref="Tick"/>, and add one line to
    /// <see cref="WidgetRegistry"/>. Widgets are rebuilt from scratch whenever the theme, profile or
    /// layout changes, so they keep no state of their own: state lives in AppState or a service.
    /// </summary>
    public abstract class WidgetBase
    {
        protected WidgetContext Ctx { get; private set; }
        /// <summary>The padded content area of this widget's panel.</summary>
        protected RectTransform Root { get; private set; }
        protected Ui Ui { get { return Ctx.Ui; } }
        protected AppState State { get { return Ctx.State; } }
        /// <summary>False once disposed. Check it in callbacks that can outlive the widget.</summary>
        protected bool IsAlive { get; private set; }

        internal void Attach(WidgetContext ctx, RectTransform root)
        {
            Ctx = ctx;
            Root = root;
            IsAlive = true;
            Build();
        }

        internal void Detach()
        {
            if (!IsAlive) return;
            IsAlive = false;
            Dispose();
        }

        /// <summary>Creates the widget's elements under <see cref="Root"/>.</summary>
        protected abstract void Build();

        /// <summary>Called about five times a second. Update text and bars here.</summary>
        public virtual void Tick(HudTime now) { }

        /// <summary>Called every frame, for the few widgets that need smooth motion.</summary>
        public virtual void Frame(HudTime now) { }

        /// <summary>Called before the widget's objects are destroyed. Unsubscribe from events here.</summary>
        public virtual void Dispose() { }

        /// <summary>Clears and rebuilds this widget, for when its structure changes (a list grew).
        /// Does nothing after the widget has been disposed.</summary>
        protected void Rebuild()
        {
            if (!IsAlive || Root == null) return;
            Ui.Clear(Root);
            Build();
        }
    }
}
