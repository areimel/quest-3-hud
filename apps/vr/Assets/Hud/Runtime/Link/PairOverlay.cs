using System;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    public enum PairState { Starting, Looking, Connecting, NotHudCode, Failed, CameraUnavailable }

    /// <summary>
    /// Pair mode's drawing: a bracketed and marked frame with a status above it on the tool layer, and a Cancel
    /// plate on the tool panel. It owns one node on each and destroys only those.
    /// </summary>
    public sealed class PairOverlay
    {
        const float FrameSide = 200f;
        /// <summary>Length of a bracket's arms, as a share of a control's height.</summary>
        const float BracketShare = 0.75f;
        const float StatusWidth = 420f, StatusHeight = 120f;
        const float CancelWidth = 160f;

        readonly HudApp app;
        readonly Action onCancel;
        readonly PeerKind peer;

        RectTransform root, dialog;
        TMP_Text statusLine, hintLine;
        Image[] brackets;
        Color[] bracketColors;

        /// <param name="peer">What is being paired; the words name it.</param>
        public PairOverlay(HudApp app, Action onCancel, PeerKind peer)
        {
            this.peer = peer;
            this.app = app;
            this.onCancel = onCancel;
        }

        /// <summary>Creates the elements afresh in the current theme. Follow with <see cref="Show"/>.</summary>
        public void Draw()
        {
            Hide();
            var ui = app.FlatUi;
            if (ui == null || app.Rig == null || app.Rig.ToolLayer == null || app.Rig.ToolPanel == null) return;

            root = Ui.Stretch(Ui.Node(app.Rig.ToolLayer, "Pair overlay"));
            DrawFrame(ui);
            DrawStatus(ui);
            DrawDialog(ui, app.Rig.ToolPanel);
        }

        public void Hide()
        {
            Ui.Remove(root);
            Ui.Remove(dialog);
            root = dialog = null;
            statusLine = hintLine = null;
            brackets = null;
            bracketColors = null;
        }

        /// <summary>Does nothing while nothing is drawn.</summary>
        public void Show(PairState state, string message)
        {
            var ui = app.FlatUi;
            if (root == null || ui == null) return;

            statusLine.text = Headline(state, message);
            hintLine.text = Hint(state);
            ui.SetAlert(statusLine, state == PairState.NotHudCode || state == PairState.Failed
                || state == PairState.CameraUnavailable);
            for (int i = 0; i < brackets.Length; i++)
            {
                if (state == PairState.Connecting) ui.SetLive(brackets[i], true);
                else brackets[i].color = bracketColors[i];
            }
        }

        // ---- Drawing ---------------------------------------------------------------------

        void DrawFrame(Ui ui)
        {
            var frame = Ui.Node(root, "Code frame");
            frame.sizeDelta = new Vector2(FrameSide, FrameSide);
            ui.Brackets(frame, ui.Theme.ControlHeight * BracketShare);
            // A registration mark in the middle of each side, as on a scan's lock.
            for (int side = 0; side <= 1; side++)
            {
                var mark = ui.Cross(frame).rectTransform;
                mark.anchorMin = mark.anchorMax = new Vector2(side, 0.5f);
            }

            brackets = frame.GetComponentsInChildren<Image>(true);
            bracketColors = new Color[brackets.Length];
            for (int i = 0; i < brackets.Length; i++) bracketColors[i] = brackets[i].color;
        }

        /// <summary>Above the frame, because the Cancel plate is below it.</summary>
        void DrawStatus(Ui ui)
        {
            var status = Ui.Node(root, "Status");
            status.pivot = new Vector2(0.5f, 0f);
            status.anchoredPosition = new Vector2(0f, FrameSide * 0.5f + ui.Theme.Gap);
            status.sizeDelta = new Vector2(StatusWidth, StatusHeight);

            var column = ui.Column(ui.Panel(status, 0f), ui.Theme.Gap, TextAnchor.LowerCenter);
            statusLine = Line(ui, column, TextStyle.Body);
            hintLine = Line(ui, column, TextStyle.Small);
        }

        static TMP_Text Line(Ui ui, RectTransform column, TextStyle style)
        {
            var label = ui.Label(column, "", style, TextAlignmentOptions.Center);
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Overflow;
            return label;
        }

        /// <summary>Bottom edge fixed, like the scan readout.</summary>
        void DrawDialog(Ui ui, RectTransform panel)
        {
            dialog = Ui.Node(panel, "Pair dialog");
            dialog.anchorMin = dialog.anchorMax = dialog.pivot = new Vector2(0.5f, 0f);
            dialog.anchoredPosition = Vector2.zero;
            dialog.sizeDelta = new Vector2(CancelWidth + 2f * Ui.Padding, ui.Theme.ControlHeight + 2f * Ui.Padding);

            var row = ui.Row(ui.Dialog(dialog), ui.Theme.Gap, TextAnchor.MiddleCenter);
            var cancel = ui.Button(row, "Cancel", onCancel);
            Ui.Layout(cancel, width: 0f, flexWidth: 1f);
        }

        // ---- Wording ---------------------------------------------------------------------

        string Headline(PairState state, string message)
        {
            bool given = !string.IsNullOrEmpty(message);
            switch (state)
            {
                case PairState.Starting: return "Starting the camera";
                case PairState.Looking: return "Look at the code on your " + PeerKinds.NameOf(peer);
                case PairState.Connecting: return given ? message : "Connecting to your " + PeerKinds.NameOf(peer);
                case PairState.NotHudCode: return given ? message : "Not a HUD pairing code";
                case PairState.Failed: return given ? "Pairing failed: " + message : "Pairing failed";
                default: return given ? message : "The camera is not available.";
            }
        }

        string Hint(PairState state)
        {
            bool phone = peer == PeerKind.Phone;
            string name = PeerKinds.NameOf(peer);
            switch (state)
            {
                // While the camera starts there is time to get the phone's screen up.
                case PairState.Starting: return phone ? "Open the pairing screen in the phone app" : "";
                // A phone's code is small, so it has to be close.
                case PairState.Looking:
                    return phone ? "Hold the phone about 25 cm away" : "Open the pairing screen in the PC app";
                case PairState.NotHudCode: return "Look at the code on your " + name;
                case PairState.Failed: return "Look at the code again to retry";
                default: return "";
            }
        }
    }
}
