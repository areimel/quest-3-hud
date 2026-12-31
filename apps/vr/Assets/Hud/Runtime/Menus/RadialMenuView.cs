using System.Collections.Generic;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// One controller's ring: a small flat world-space canvas over its thumbstick, turned to face the
    /// head. It takes no ray. Without a controller visual in the scene it shows nothing.
    /// </summary>
    public sealed class RadialMenuView
    {
        /// <summary>Metres a canvas unit: text at 0.45 m looks as large as visor text does at 1 m.</summary>
        const float UnitMetres = 0.00045f;
        /// <summary>How far above the thumbstick the ring's middle is, in metres.</summary>
        const float Lift = 0.065f;
        /// <summary>The top of Meta's thumbstick in the controller's space, for the right hand.</summary>
        static readonly Vector3 StickTop = new Vector3(0.006f, -0.020f, 0.060f);
        const float SearchSeconds = 1f;
        const int SortingOrder = 35;

        const float Radius = 95f, CrowdedRadius = 125f;
        const int CrowdedOver = 5;
        const float TickInner = 0.3f, TickOuter = 0.5f, DotReach = 0.55f, DotSize = 9f, MarkSize = 6f;
        const float LabelWidth = 120f, LabelHeight = 20f, UnderLabel = 14f, PointedSize = 1.2f;
        const float DisabledAlpha = 0.7f;
        /// <summary>How much wider the plate is than the ring of label centres.</summary>
        const float PlateMargin = 100f;
        const int MaxLetters = 14;
        const string SoonText = "Soon";

        readonly bool left;
        readonly string visualName;
        Transform visual, anchor;
        GameObject root;
        float nextSearch;

        Ui shownUi;
        IReadOnlyList<MenuSlot> shown;
        int shownPointed;
        float radius;
        RectTransform dot;

        public RadialMenuView(bool left)
        {
            this.left = left;
            visualName = (left ? "Left" : "Right") + " Controller Visual";
        }

        /// <summary>The ring's canvas, or null until it has been built.</summary>
        public GameObject Root { get { return root; } }

        public bool IsShown { get { return root != null && root.activeInHierarchy; } }

        /// <summary>The controller's visual, or null when the scene has none.</summary>
        internal Transform Visual { get { Attach(); return visual; } }

        /// <summary>Call every frame the ring is up: it follows the head and the stick.</summary>
        public void Show(Ui ui, IReadOnlyList<MenuSlot> slots, int pointed, Vector2 stick)
        {
            // A controller that is not tracked is switched off, and its ring with it.
            if (!Attach() || !visual.gameObject.activeInHierarchy) return;
            root.SetActive(true);
            // Before the labels are made: text takes its edge sharpness from the scale it is made at.
            Place();
            if (ui != shownUi || pointed != shownPointed || !SameAsShown(slots))
            {
                global::Hud.Ui.Clear(root.transform);
                Build(ui, slots, pointed);
                shownUi = ui;
                shown = slots;
                shownPointed = pointed;
            }
            dot.anchoredPosition = Vector2.ClampMagnitude(stick, 1f) * (radius * DotReach);
        }

        public void Hide()
        {
            if (root != null) root.SetActive(false);
        }

        public void Dispose()
        {
            if (anchor != null) Object.Destroy(anchor.gameObject);
            anchor = null;
            root = null;
            visual = null;
        }

        // ---- The controller --------------------------------------------------------------

        /// <summary>Finds the controller and makes the canvas, again after a scene load destroys them.</summary>
        bool Attach()
        {
            if (root != null) return true;
            if (Time.unscaledTime < nextSearch) return false;
            Dispose();
            // The visuals may be inactive: they are switched on when a controller is picked up.
            foreach (var candidate in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,
                FindObjectsSortMode.None))
            {
                if (candidate.name != visualName) continue;
                visual = candidate;
                break;
            }
            if (visual == null)
            {
                nextSearch = Time.unscaledTime + SearchSeconds;
                return false;
            }

            // The template turns and mirrors its visual. The anchor undoes that, as ControllerModels'
            // holder does, so that it is in the controller's own space and nothing on it is mirrored.
            anchor = new GameObject("Stick menu anchor").transform;
            anchor.SetParent(visual, false);
            var scale = visual.localScale;
            var unturn = Quaternion.Inverse(visual.localRotation);
            var unscale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            anchor.localScale = unscale;
            anchor.localRotation = unturn;
            anchor.localPosition = Vector3.Scale(unscale, unturn * -visual.localPosition);

            root = new GameObject("Stick menu ring", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(anchor, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1
                | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            canvas.sortingOrder = SortingOrder;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 4f;
            scaler.referencePixelsPerUnit = 100f;
            root.SetActive(false);
            shownUi = null;
            shown = null;
            return true;
        }

        /// <summary>Over the stick, facing the head, with the top of the ring up in the wearer's view.</summary>
        void Place()
        {
            var stickTop = StickTop;
            if (left) stickTop.x = -stickTop.x;
            var position = anchor.TransformPoint(stickTop) + Vector3.up * Lift;

            var rotation = anchor.rotation;
            var head = Camera.main;
            if (head != null)
            {
                var away = position - head.transform.position;
                // The head's up, not the world's: that still works looking straight down at a hand.
                if (away.sqrMagnitude > 1e-6f) rotation = Quaternion.LookRotation(away, head.transform.up);
            }
            var rt = root.transform;
            rt.SetPositionAndRotation(position, rotation);
            var parent = anchor.lossyScale;
            if (parent.x == 0f || parent.y == 0f || parent.z == 0f) return;
            rt.localScale = new Vector3(UnitMetres / parent.x, UnitMetres / parent.y, UnitMetres / parent.z);
        }

        // ---- The ring --------------------------------------------------------------------

        bool SameAsShown(IReadOnlyList<MenuSlot> slots)
        {
            if (shown == null || shown.Count != slots.Count) return false;
            for (int i = 0; i < slots.Count; i++)
            {
                MenuSlot was = shown[i], now = slots[i];
                if (was.Id != now.Id || was.Label != now.Label || was.Kind != now.Kind
                    || was.Enabled != now.Enabled || was.Current != now.Current) return false;
            }
            return true;
        }

        void Build(Ui ui, IReadOnlyList<MenuSlot> slots, int pointed)
        {
            var canvas = (RectTransform)root.transform;
            int count = slots.Count;
            radius = count > CrowdedOver ? CrowdedRadius : Radius;
            float side = 2f * radius + PlateMargin;
            canvas.sizeDelta = new Vector2(side, side);
            // The ring floats in front of the visor and the room, so it gets the themed plate: without
            // one the greyed labels are lost over a widget.
            var ring = ui.Dialog(canvas, 0f);

            // Ticks on the borders between wedges: every other one of twice as many directions.
            for (int i = 0; count > 1 && i < count; i++)
            {
                var border = Towards(2 * i + 1, 2 * count);
                ui.Line(ring, border * (radius * TickInner), border * (radius * TickOuter), LineFade.None);
            }
            ui.Cross(ring);
            for (int i = 0; i < count; i++) Slot(ui, ring, slots[i], Towards(i, count) * radius, i == pointed);

            var marker = ui.Block(ring, ui.LiveColor, shaped: true);
            dot = marker.rectTransform;
            dot.sizeDelta = new Vector2(DotSize, DotSize);
        }

        static void Slot(Ui ui, RectTransform ring, MenuSlot slot, Vector2 at, bool pointed)
        {
            Color color = pointed ? ui.LiveColor : (slot.Current ? ui.Accent : ui.Text);
            if (!slot.Enabled)
            {
                // Pointed at, a greyed slot brightens but never looks ready to pick.
                color = ui.Muted;
                if (!pointed) color.a *= DisabledAlpha;
            }

            var label = Text(ui, ring, Short(slot.Label), color, at);
            // Size as well as colour marks the pointed slot.
            if (pointed) label.fontSize *= PointedSize;

            var under = at + Vector2.down * UnderLabel;
            if (slot.Kind == MenuSlotKind.ComingSoon) Text(ui, ring, SoonText, color, under);
            if (!slot.Current) return;
            var mark = ui.Block(ring, ui.Accent, shaped: true).rectTransform;
            mark.sizeDelta = new Vector2(MarkSize, MarkSize);
            mark.anchoredPosition = under;
        }

        static TMP_Text Text(Ui ui, RectTransform ring, string text, Color color, Vector2 at)
        {
            var label = ui.Label(ring, text, TextStyle.Small, TextAlignmentOptions.Center, color);
            label.overflowMode = TextOverflowModes.Overflow;
            label.rectTransform.sizeDelta = new Vector2(LabelWidth, LabelHeight);
            label.rectTransform.anchoredPosition = at;
            return label;
        }

        /// <summary>Profile names are the wearer's own, and a long one would run into its neighbours.</summary>
        static string Short(string name)
        {
            return name.Length <= MaxLetters ? name : name.Substring(0, MaxLetters - 1) + "\u2026";
        }

        static Vector2 Towards(int index, int count)
        {
            float x, y;
            RadialMenuMath.Direction(index, count, out x, out y);
            return new Vector2(x, y);
        }
    }
}
