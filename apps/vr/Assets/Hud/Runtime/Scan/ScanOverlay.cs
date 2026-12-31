using System.Collections.Generic;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// The scan mode's line work on the head-locked tool layer: the reticle, a bracket around each
    /// detected object, registration marks on the locked one and a short status under the reticle. It owns one node and destroys only that.
    /// Everything but <see cref="Draw"/> does nothing while nothing is drawn.
    /// </summary>
    public sealed class ScanOverlay
    {
        const float TickLength = 10f, TickOffset = 15f;
        /// <summary>The locked box and up to six others.</summary>
        const int BoxCount = 7;
        const float MinBoxSize = 40f;
        /// <summary>Length of a bracket's arms, as a share of a control's height.</summary>
        const float BracketShare = 0.5f;
        const float SettleScale = 1.15f;
        const float StatusWidth = 320f, StatusHeight = 80f, StatusDrop = 40f;
        const float BarWidth = 160f, BarHeight = 8f;

        sealed class Box
        {
            public RectTransform Root;
            public Image[] Lines;
        }

        readonly HudApp app;
        readonly Image[] reticle = new Image[4];
        readonly Box[] boxes = new Box[BoxCount];

        RectTransform root;
        TMP_Text nameLine, hintLine;
        HudBar bar;
        string shownLabel;          // the detector label the name line was made from
        int lockId = -1;
        float settleStart;

        public ScanOverlay(HudApp app)
        {
            this.app = app;
        }

        /// <summary>Creates the elements afresh in the current theme, showing the searching state.</summary>
        public void Draw()
        {
            Hide();
            var ui = app.FlatUi;
            var layer = app.Rig != null ? app.Rig.ToolLayer : null;
            if (ui == null || layer == null) return;

            root = Ui.Stretch(Ui.Node(layer, "Scan overlay"));
            DrawReticle(ui);
            float arm = ui.Theme.ControlHeight * BracketShare;
            for (int i = 0; i < boxes.Length; i++) boxes[i] = DrawBox(ui, arm, i == 0);
            DrawStatus(ui);
        }

        public void Hide()
        {
            Ui.Remove(root);
            root = null;
            nameLine = null;
            hintLine = null;
            bar = null;
            shownLabel = null;
        }

        /// <summary>Shows only a line of text, for when there is nothing to aim with.</summary>
        public void ShowMessage(string text)
        {
            if (root == null) return;
            ShowReticle(false);
            foreach (var box in boxes) SetActive(box.Root, false);
            SetActive(bar.Root, false);
            SetName(null);
            hintLine.textWrappingMode = TextWrappingModes.Normal;
            SetText(hintLine, text);
        }

        /// <summary>Brings the drawing up to date. Called every frame.</summary>
        public void Show(ScanPhase phase, float progress, TargetLock targets, string label,
            IReadOnlyList<Detection> detections, CameraView view)
        {
            var ui = app.FlatUi;
            if (root == null || ui == null) return;
            bool locked = targets != null && targets.HasTarget;

            ShowReticle(true);
            foreach (var image in reticle) ui.SetLive(image, locked, ui.RailColor);
            ShowLocked(ui, locked, targets, view);
            ShowOthers(locked, targets, detections, view);

            SetName(locked ? label : null);
            hintLine.textWrappingMode = TextWrappingModes.NoWrap;
            SetText(hintLine, Hint(phase));
            bool scanning = phase == ScanPhase.Scanning;
            SetActive(bar.Root, scanning);
            if (scanning) bar.Set(progress);
        }

        // ---- Drawing ---------------------------------------------------------------------

        void DrawReticle(Ui ui)
        {
            var offsets = new[]
            {
                new Vector2(0f, TickOffset), new Vector2(0f, -TickOffset),
                new Vector2(-TickOffset, 0f), new Vector2(TickOffset, 0f),
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                var tick = ui.Tick(root, offsets[i].x == 0f, TickLength);
                tick.anchoredPosition = offsets[i];
                reticle[i] = tick.GetComponent<Image>();
            }
        }

        Box DrawBox(Ui ui, float arm, bool locked)
        {
            var node = Ui.Node(root, locked ? "Locked box" : "Box");
            ui.Bracket(node, Corner.TopLeft, arm);
            ui.Bracket(node, Corner.TopRight, arm);
            ui.Bracket(node, Corner.BottomLeft, arm);
            ui.Bracket(node, Corner.BottomRight, arm);
            // Beside the brackets, never inside them: a mark in the middle of each side of the lock.
            if (locked)
                for (int side = 0; side <= 1; side++)
                {
                    var mark = ui.Cross(node).rectTransform;
                    mark.anchorMin = mark.anchorMax = new Vector2(side, 0.5f);
                }
            var box = new Box { Root = node, Lines = node.GetComponentsInChildren<Image>(true) };
            if (locked) foreach (var line in box.Lines) ui.SetLive(line, true);
            node.gameObject.SetActive(false);
            return box;
        }

        void DrawStatus(Ui ui)
        {
            var status = Ui.Node(root, "Status");
            status.pivot = new Vector2(0.5f, 1f);
            status.anchoredPosition = new Vector2(0f, -StatusDrop);
            status.sizeDelta = new Vector2(StatusWidth, StatusHeight);

            // No padding: the lines need the whole height, and the patch hugs the text anyway.
            var column = ui.Column(ui.Panel(status, 0f), ui.Theme.Gap, TextAnchor.UpperCenter);

            nameLine = ui.Label(column, "", TextStyle.Body, TextAlignmentOptions.Center);
            // Keeps its height while empty, so the hint does not jump as the lock comes and goes.
            nameLine.overflowMode = TextOverflowModes.Overflow;
            Ui.Layout(nameLine, height: nameLine.GetPreferredValues("X").y);
            nameLine.text = "";

            var barRow = ui.Row(column, Ui.Spacing, TextAnchor.MiddleCenter);
            Ui.Layout(barRow, height: BarHeight, flexHeight: 0f);
            bar = ui.Bar(barRow, BarHeight, ui.LiveColor);
            Ui.Layout(bar.Root, width: BarWidth, flexWidth: 0f);
            bar.Root.gameObject.SetActive(false);

            hintLine = ui.Label(column, Hint(ScanPhase.Searching), TextStyle.Small, TextAlignmentOptions.Center);
            hintLine.overflowMode = TextOverflowModes.Overflow;
        }

        // ---- Updating --------------------------------------------------------------------

        void ShowLocked(Ui ui, bool locked, TargetLock targets, CameraView view)
        {
            var box = boxes[0];
            if (!locked)
            {
                SetActive(box.Root, false);
                return;
            }
            if (targets.LockId != lockId)
            {
                lockId = targets.LockId;
                VisorEffects.Kick(0.5f);
                settleStart = Time.unscaledTime;
            }
            if (!Place(box, targets.Target, view)) return;

            float seconds = ui.Theme.EnterSeconds;
            float t = app.State.EffectsEnabled && seconds > 0f ? (Time.unscaledTime - settleStart) / seconds : 1f;
            box.Root.localScale = Vector3.one * Mathf.Lerp(SettleScale, 1f, Mathf.SmoothStep(0f, 1f, t));
        }

        void ShowOthers(bool locked, TargetLock targets, IReadOnlyList<Detection> detections, CameraView view)
        {
            int next = 1;
            int count = detections != null ? detections.Count : 0;
            for (int i = 0; i < count && next < boxes.Length; i++)
            {
                var detection = detections[i];
                if (locked && detection.ClassId == targets.Target.ClassId
                    && Detection.Iou(detection, targets.Target) >= TargetLock.SameObjectIou) continue;
                if (Place(boxes[next], detection, view)) next++;
            }
            for (; next < boxes.Length; next++) SetActive(boxes[next].Root, false);
        }

        /// <summary>Puts a box around a detection, or hides it if the detection is off the canvas.</summary>
        static bool Place(Box box, Detection detection, CameraView view)
        {
            FlatRect rect;
            bool placed = ToolPlane.TryPlace(detection, view, out rect);
            SetActive(box.Root, placed);
            if (!placed) return false;
            box.Root.anchoredPosition = new Vector2(rect.X, rect.Y);
            box.Root.sizeDelta = new Vector2(Mathf.Max(MinBoxSize, rect.Width), Mathf.Max(MinBoxSize, rect.Height));
            return true;
        }

        void ShowReticle(bool shown)
        {
            foreach (var image in reticle) SetActive(image.transform, shown);
        }

        void SetName(string label)
        {
            string wanted = label ?? "";
            if (wanted == shownLabel) return;
            shownLabel = wanted;
            nameLine.text = wanted.Length == 0 ? "" : ScanFormat.Title(wanted, null);
        }

        static string Hint(ScanPhase phase)
        {
            switch (phase)
            {
                case ScanPhase.Searching: return "Looking for objects";
                case ScanPhase.Locked: return "Hold the trigger to scan";
                default: return "Scanning";
            }
        }

        static void SetText(TMP_Text label, string text)
        {
            string wanted = text ?? "";
            if (label.text != wanted) label.text = wanted;
        }

        static void SetActive(Transform target, bool on)
        {
            if (target.gameObject.activeSelf != on) target.gameObject.SetActive(on);
        }
    }
}
