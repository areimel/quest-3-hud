using System;
using System.Collections.Generic;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

namespace Hud
{
    /// <summary>
    /// The two ways the HUD speaks up. A notice is a brief line under the top strip. An alert is an
    /// emergency: it takes the head-locked centre with sound and haptics until it is acknowledged. One
    /// that times out unseen stays as a line until acknowledged. Alerts queue, and notices never replace them.
    /// </summary>
    public sealed class AlertOverlay
    {
        const float NoticeSeconds = 2.5f;
        const float FadeSeconds = 0.35f;
        const float OnsetSeconds = 0.25f;
        const float OnsetScale = 0.94f;
        const float LineHeight = 32f, LineGap = 6f, LinePadding = 3f;
        const int LineSortingOrder = 30;

        struct Message
        {
            public int Id;
            public string Title, Text;
            public Action OnAcknowledged;
            public string Line { get { return string.IsNullOrEmpty(Title) ? Text : Title + ": " + Text; } }
        }

        readonly HudApp app;
        readonly RectTransform zone, line;
        readonly CanvasGroup zoneGroup, lineGroup;
        readonly AudioSource audio;
        readonly Queue<Message> waiting = new Queue<Message>();
        AudioClip beep;

        Message? current;           // the alert in the centre
        RectTransform currentBody;
        float currentSince;
        string notice;              // a brief notice
        Message? unseen;            // the last alert that timed out without being acknowledged
        int lastId;
        float noticeUntil;

        /// <summary>Whether an alert is in the centre now.</summary>
        public bool IsAlerting { get { return current.HasValue; } }

        public AlertOverlay(HudApp app)
        {
            this.app = app;
            zone = app.Rig.CentreZone;
            var top = SectionLayout.Get(SectionId.TopCenter).Rect;
            line = app.Rig.AddCanvas("Notice line",
                new FlatRect(top.X, top.Bottom - LineGap - LineHeight / 2f, top.Width, LineHeight),
                sortingOrder: LineSortingOrder);
            zoneGroup = Passive(zone);
            lineGroup = Passive(line);

            audio = app.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;
            // A rebuild replaces the UI kits, so whatever is showing is redrawn in the new theme.
            app.Rebuilt += Redraw;
        }

        static CanvasGroup Passive(RectTransform canvas)
        {
            var group = canvas.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            return group;
        }

        // ---- Speaking up -----------------------------------------------------------------

        /// <summary>A brief line under the top strip, for routine news.</summary>
        public void Notify(string text)
        {
            notice = text;
            noticeUntil = Time.unscaledTime + NoticeSeconds;
            DrawLine();
        }

        /// <summary>An emergency in the centre. Waits its turn if another is showing.</summary>
        /// <param name="onAcknowledged">Called when the wearer acknowledges this alert, not another.</param>
        /// <returns>An id for <see cref="Withdraw"/>.</returns>
        public int Alert(string title, string message, Action onAcknowledged = null)
        {
            waiting.Enqueue(new Message { Id = ++lastId, Title = title, Text = message, OnAcknowledged = onAcknowledged });
            return lastId;
        }

        /// <summary>Takes back an alert that no longer applies, wherever it is; nothing is acknowledged.</summary>
        public void Withdraw(int id)
        {
            if (current.HasValue && current.Value.Id == id)
            {
                current = null;
                DrawAlert();
            }
            if (unseen.HasValue && unseen.Value.Id == id)
            {
                unseen = null;
                DrawLine();
            }
            for (int i = waiting.Count; i > 0; i--)
            {
                var message = waiting.Dequeue();
                if (message.Id != id) waiting.Enqueue(message);
            }
        }

        /// <summary>For callers that predate the two kinds. Alerts are held for the theme's time instead.</summary>
        public void Show(string title, string message, bool alert = false, float seconds = NoticeSeconds)
        {
            if (alert) Alert(title, message);
            else Notify(new Message { Title = title, Text = message }.Line);
        }

        /// <summary>The wearer has seen it: clears the alert in the centre, or else the line one left behind.</summary>
        public void Acknowledge()
        {
            Message? seen = current ?? unseen;
            if (!seen.HasValue) return;
            if (current.HasValue) current = null;
            else unseen = null;
            Redraw();
            app.Events.Publish(new AlertAcknowledged(true));
            if (seen.Value.OnAcknowledged != null) seen.Value.OnAcknowledged();
        }

        // ---- Running ---------------------------------------------------------------------

        public void Tick()
        {
            if (app.FlatUi == null) return;
            float now = Time.unscaledTime;

            if (current.HasValue && now - currentSince >= app.FlatUi.Theme.AlertSeconds) Collapse();
            if (!current.HasValue && waiting.Count > 0) Begin(waiting.Dequeue());
            if (current.HasValue) AnimateOnset(now - currentSince);

            if (notice == null) return;
            float remaining = noticeUntil - now;
            if (remaining <= 0f)
            {
                notice = null;
                DrawLine();
            }
            else if (app.State.EffectsEnabled) lineGroup.alpha = Mathf.Clamp01(remaining / FadeSeconds);
        }

        void Begin(Message message)
        {
            current = message;
            currentSince = Time.unscaledTime;
            // Only alerts come here, never notices, so each one is urgent.
            app.Events.Publish(new AlertRaised(true));
            DrawAlert();
            if (app.State.SoundEnabled) audio.PlayOneShot(Beep(), 0.6f);
            Pulse(XRNode.LeftHand);
            Pulse(XRNode.RightHand);
        }

        void Collapse()
        {
            unseen = current;
            current = null;
            DrawAlert();
            DrawLine();
        }

        /// <summary>One smooth fade with a slight growth; nothing flashes.</summary>
        void AnimateOnset(float elapsed)
        {
            float t = app.State.EffectsEnabled ? Mathf.SmoothStep(0f, 1f, elapsed / OnsetSeconds) : 1f;
            zoneGroup.alpha = t;
            if (currentBody != null) currentBody.localScale = Vector3.one * Mathf.Lerp(OnsetScale, 1f, t);
        }

        // ---- Drawing ---------------------------------------------------------------------

        void Redraw()
        {
            DrawAlert();
            DrawLine();
        }

        void DrawAlert()
        {
            Ui.Clear(zone);
            currentBody = null;
            var ui = app.FlatUi;
            if (!current.HasValue || ui == null)
            {
                zoneGroup.alpha = 0f;
                return;
            }
            currentBody = Ui.Stretch(Ui.Node(zone, "Alert"));
            var column = ui.Column(ui.Dialog(currentBody), Ui.Spacing, TextAnchor.MiddleCenter);
            DrawTitle(ui, column, current.Value.Title);
            var text = ui.Label(column, current.Value.Text, TextStyle.Hero, TextAlignmentOptions.Center);
            text.textWrappingMode = TextWrappingModes.Normal;
            AnimateOnset(Time.unscaledTime - currentSince);
        }

        /// <summary>The title on a faint strip of the theme's pattern, which adds no height.</summary>
        static void DrawTitle(Ui ui, RectTransform column, string title)
        {
            var strip = ui.Column(column, 0f);
            var tint = ui.Alert;
            tint.a = ui.Theme.PatternOpacity;
            ui.Pattern(strip, ui.Theme.PanelPattern, tint);
            ui.Label(strip, title, TextStyle.Title, TextAlignmentOptions.Center, ui.Alert);
        }

        void DrawLine()
        {
            Ui.Clear(line);
            var ui = app.Ui;
            string text = notice ?? (unseen.HasValue ? unseen.Value.Line : null);
            if (text == null || ui == null)
            {
                lineGroup.alpha = 0f;
                return;
            }
            Color? color = null;
            if (notice == null) color = ui.Alert;
            var label = ui.Label(ui.Panel(line, LinePadding), text, TextStyle.Body, TextAlignmentOptions.Center, color);
            Ui.Stretch(label.rectTransform);
            lineGroup.alpha = 1f;
        }

        static void Pulse(XRNode node)
        {
            var device = InputDevices.GetDeviceAtXRNode(node);
            if (device.isValid) device.SendHapticImpulse(0, 0.6f, 0.25f);
        }

        /// <summary>Two short tones, generated so the project needs no audio files.</summary>
        AudioClip Beep()
        {
            if (beep != null) return beep;
            const int rate = 24000;
            const float length = 0.42f;
            var samples = new float[(int)(rate * length)];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)rate;
                bool second = t > 0.22f;
                float local = second ? t - 0.22f : t;
                if (local > 0.16f) continue;
                float envelope = Mathf.Clamp01(local / 0.01f) * Mathf.Clamp01((0.16f - local) / 0.04f);
                samples[i] = Mathf.Sin(2f * Mathf.PI * (second ? 1175f : 880f) * t) * envelope * 0.5f;
            }
            beep = AudioClip.Create("HudBeep", samples.Length, 1, rate, false);
            beep.SetData(samples, 0);
            return beep;
        }
    }
}
