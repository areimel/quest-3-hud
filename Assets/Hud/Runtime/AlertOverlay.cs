using TMPro;
using UnityEngine;
using UnityEngine.XR;

namespace Hud
{
    /// <summary>
    /// Brief messages in the otherwise empty centre of the view: a profile name on switching, or a
    /// timer finishing. Alerts can also beep and pulse the controllers.
    /// </summary>
    public sealed class AlertOverlay
    {
        const float FadeSeconds = 0.35f;

        readonly HudApp app;
        readonly RectTransform zone;
        readonly CanvasGroup group;
        readonly AudioSource audio;
        AudioClip beep;
        float hideAt = -1f;

        public AlertOverlay(HudApp app)
        {
            this.app = app;
            zone = app.Rig.CentreZone;
            group = zone.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            audio = app.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;
        }

        /// <summary>Shows a message for a few seconds. <paramref name="alert"/> adds sound and haptics.</summary>
        public void Show(string title, string message, bool alert = false, float seconds = 2f)
        {
            var ui = app.Ui;
            if (ui == null) return;
            Ui.Clear(zone);
            var content = ui.Panel(zone);
            var column = ui.Column(content, 2f, TextAnchor.MiddleCenter);
            var heading = ui.Label(column, title, TextStyle.Title, TextAlignmentOptions.Center, alert ? ui.Alert : ui.Primary);
            heading.textWrappingMode = TextWrappingModes.NoWrap;
            ui.Label(column, message, TextStyle.Value, TextAlignmentOptions.Center);

            group.alpha = 1f;
            hideAt = Time.unscaledTime + Mathf.Max(0.5f, seconds);
            if (!alert) return;

            if (app.State.SoundEnabled) audio.PlayOneShot(Beep(), 0.6f);
            Pulse(XRNode.LeftHand);
            Pulse(XRNode.RightHand);
        }

        public void Tick()
        {
            if (hideAt < 0f) return;
            float remaining = hideAt - Time.unscaledTime;
            if (remaining <= 0f)
            {
                hideAt = -1f;
                group.alpha = 0f;
                Ui.Clear(zone);
                return;
            }
            group.alpha = Mathf.Clamp01(remaining / FadeSeconds);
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
