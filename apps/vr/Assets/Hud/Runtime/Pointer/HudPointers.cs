using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Hud
{
    /// <summary>
    /// The pointers of both controllers and both hands: finds the rig's interactors, restyles their rays
    /// and gives each a landing dot and haptics.
    /// </summary>
    public sealed class HudPointers
    {
        readonly HudApp app;
        readonly List<PointerCursor> cursors = new List<PointerCursor>();
        /// <summary>One for each cursor, in the same order.</summary>
        readonly List<PointerHaptics> haptics = new List<PointerHaptics>();

        public HudPointers(HudApp app)
        {
            this.app = app;
            Find();
        }

        public IReadOnlyList<PointerCursor> Cursors { get { return cursors; } }

        /// <summary>Restyles every pointer, taking up any interactor that has appeared since.</summary>
        public void Apply(Color accent)
        {
            Find();
            foreach (var cursor in cursors)
            {
                cursor.SetColor(accent);
                foreach (var line in cursor.Interactor.GetComponentsInChildren<CurveVisualController>(true))
                    PointerStyle.Apply(line, accent, cursor.IsHand);
            }
        }

        public void Tick()
        {
            foreach (var pulse in haptics) pulse.Tick();
        }

        public void Dispose()
        {
            for (int i = cursors.Count - 1; i >= 0; i--) Remove(i);
        }

        void Find()
        {
            for (int i = cursors.Count - 1; i >= 0; i--)
                if (cursors[i] == null || cursors[i].Interactor == null) Remove(i);

            // Inactive ones too: the rig switches hands and controllers on only as they are tracked.
            var found = UnityEngine.Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            foreach (var interactor in found)
            {
                if (cursors.Exists(cursor => cursor.Interactor == interactor)) continue;
                var go = new GameObject("Pointer cursor");
                go.layer = app.gameObject.layer;
                // Under the app, which never moves, so that it lasts as long as the app does.
                go.transform.SetParent(app.transform, false);
                var added = go.AddComponent<PointerCursor>();
                added.Bind(interactor, IsHand(interactor.transform));
                cursors.Add(added);
                haptics.Add(new PointerHaptics(interactor, () => app.State.HapticsEnabled));
            }
        }

        void Remove(int index)
        {
            haptics[index].Dispose();
            haptics.RemoveAt(index);
            if (cursors[index] != null) UnityEngine.Object.Destroy(cursors[index].gameObject);
            cursors.RemoveAt(index);
        }

        /// <summary>The rig keeps each hand's interactors under an object named for the hand.</summary>
        static bool IsHand(Transform node)
        {
            for (; node != null; node = node.parent)
                if (node.name.IndexOf("Hand", StringComparison.Ordinal) >= 0) return true;
            return false;
        }
    }
}
