using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// One small line of detector speed figures at the bottom of the head-locked tool layer, in
    /// development builds only. It owns one node and destroys only that.
    /// </summary>
    public sealed class DetectorSpeedLine
    {
        // Lifted clear of the widgets along the bottom of the view, and below a mode's own status block.
        const float Width = 640f, Height = 32f, BottomLift = 190f;

        readonly HudApp app;
        RectTransform root;
        TMP_Text label;

        public DetectorSpeedLine(HudApp app)
        {
            this.app = app;
        }

        /// <summary>Creates the line afresh, and empty, in the current theme.</summary>
        public void Draw()
        {
            Hide();
            if (!Debug.isDebugBuild) return;
            var ui = app.FlatUi;
            var layer = app.Rig != null ? app.Rig.ToolLayer : null;
            if (ui == null || layer == null) return;

            root = Ui.Node(layer, "Detector speed");
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0f);
            root.anchoredPosition = new Vector2(0f, BottomLift);
            root.sizeDelta = new Vector2(Width, Height);

            label = ui.Label(ui.Panel(root, 0f), "", TextStyle.Small, TextAlignmentOptions.Center);
            Ui.Stretch(label.rectTransform);
            label.overflowMode = TextOverflowModes.Overflow;
        }

        public void Hide()
        {
            Ui.Remove(root);
            root = null;
            label = null;
        }

        public void Set(string text)
        {
            if (label != null && label.text != text) label.text = text;
        }
    }
}
