using System;
using System.Collections.Generic;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// The plate that shows what a scan found, with its buttons, on the tool panel. Its bottom edge is
    /// fixed, so the buttons stay under the ray when the description arrives. It owns one node and
    /// destroys only that.
    /// </summary>
    public sealed class ScanReadout
    {
        const float Width = 360f, MaxHeight = 360f;
        const float TextWidth = Width - 2f * Ui.Padding;
        const int SummaryLines = 4, ErrorLines = 2, MaxDetails = 3;

        readonly HudApp app;
        readonly Action onSave, onCatalog, onDismiss;

        RectTransform root;
        CanvasGroup group;
        float fadeStart, fadeSeconds;   // no fade while fadeSeconds is 0

        public ScanReadout(HudApp app, Action onSave, Action onCatalog, Action onDismiss)
        {
            this.app = app;
            this.onSave = onSave;
            this.onCatalog = onCatalog;
            this.onDismiss = onDismiss;
        }

        /// <summary>Draws the result, replacing what is up. It fades in only if nothing was up.</summary>
        public void Show(ScanResult result, bool saved, bool canSave, bool canBrowse)
        {
            bool wasHidden = root == null;
            Remove();
            var ui = app.FlatUi;
            var panel = app.Rig != null ? app.Rig.ToolPanel : null;
            if (result == null || ui == null || panel == null) return;

            root = Ui.Node(panel, "Scan readout");
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0f);
            root.anchoredPosition = Vector2.zero;
            root.sizeDelta = new Vector2(Width, MaxHeight);
            group = root.gameObject.AddComponent<CanvasGroup>();

            var column = ui.Column(ui.Dialog(root), ui.Theme.Gap);
            ui.Label(column, ScanFormat.Title(result.Label, result.Description), TextStyle.Value);
            ui.Label(column, Meta(result), TextStyle.Small);
            ui.Divider(column);
            DrawBody(ui, column, result);
            DrawButtons(ui, column, saved, canSave, canBrowse);

            LayoutRebuilder.ForceRebuildLayoutImmediate(column);
            float height = LayoutUtility.GetPreferredHeight(column) + 2f * Ui.Padding;
            root.sizeDelta = new Vector2(Width, Mathf.Min(MaxHeight, height));

            if (wasHidden)
            {
                fadeStart = Time.unscaledTime;
                fadeSeconds = app.State.EffectsEnabled ? ui.Theme.EnterSeconds : 0f;
            }
            Tick();
        }

        /// <summary>Runs the fade-in.</summary>
        public void Tick()
        {
            if (group == null) return;
            group.alpha = fadeSeconds > 0f ? Mathf.Clamp01((Time.unscaledTime - fadeStart) / fadeSeconds) : 1f;
        }

        public void Hide()
        {
            Remove();
            fadeSeconds = 0f;
        }

        void Remove()
        {
            if (root != null)
            {
                root.SetParent(null, false);
                UnityEngine.Object.Destroy(root.gameObject);
            }
            root = null;
            group = null;
        }

        // ---- Drawing ---------------------------------------------------------------------

        static string Meta(ScanResult result)
        {
            var parts = new List<string>();
            if (result.Description != null) Add(parts, result.Description.Category);
            Add(parts, ScanFormat.Confidence(result.Confidence));
            Add(parts, ScanFormat.Distance(result.DistanceMetres));
            return string.Join(", ", parts);
        }

        static void Add(List<string> parts, string part)
        {
            if (!string.IsNullOrWhiteSpace(part)) parts.Add(part.Trim());
        }

        static void DrawBody(Ui ui, RectTransform column, ScanResult result)
        {
            switch (result.Status)
            {
                case DescribeStatus.Pending:
                    ui.Label(column, "Analysing…", TextStyle.Small);
                    break;

                case DescribeStatus.Failed:
                    var error = Wrapped(ui, column, "No description: " + result.Error, TextStyle.Small, ErrorLines);
                    ui.SetAlert(error, true);
                    break;

                case DescribeStatus.Done:
                    var description = result.Description;
                    if (description == null) return;
                    if (!string.IsNullOrWhiteSpace(description.Summary))
                        Wrapped(ui, column, description.Summary, TextStyle.Body, SummaryLines);
                    if (description.Details == null) return;
                    int shown = 0;
                    foreach (string detail in description.Details)
                    {
                        if (string.IsNullOrWhiteSpace(detail)) continue;
                        ui.Label(column, detail, TextStyle.Small);
                        if (++shown == MaxDetails) break;
                    }
                    break;
            }
        }

        /// <summary>A wrapped label, as tall as its text up to <paramref name="maxLines"/>.</summary>
        static TMP_Text Wrapped(Ui ui, RectTransform column, string text, TextStyle style, int maxLines)
        {
            var label = ui.Label(column, "", style);
            label.textWrappingMode = TextWrappingModes.Normal;
            float line = label.GetPreferredValues("X").y;
            float full = label.GetPreferredValues(text, TextWidth, 0f).y;
            label.text = text;      // set after measuring, which disturbs what the label holds
            Ui.Layout(label, height: Mathf.Min(full, maxLines * line) + 1f);
            return label;
        }

        void DrawButtons(Ui ui, RectTransform column, bool saved, bool canSave, bool canBrowse)
        {
            var row = ui.Row(column, ui.Theme.Gap, TextAnchor.MiddleCenter);
            if (canSave)
            {
                var save = Add(ui, row, saved ? "Saved" : "Save", onSave, true);
                save.interactable = !saved;
            }
            if (canBrowse) Add(ui, row, "Catalog", onCatalog, false);
            Add(ui, row, "Dismiss", onDismiss, false);
        }

        /// <summary>A button that takes an equal share of the row.</summary>
        static Button Add(Ui ui, RectTransform row, string text, Action onClick, bool emphasised)
        {
            var button = ui.Button(row, text, onClick, emphasised);
            Ui.Layout(button, width: 0f, flexWidth: 1f);
            return button;
        }
    }
}
