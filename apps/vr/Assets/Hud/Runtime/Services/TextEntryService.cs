using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// Asks the wearer for a line of text using the headset's system keyboard (which also offers
    /// dictation). Only one request is open at a time.
    /// </summary>
    public sealed class TextEntryService : IHudService
    {
        TouchScreenKeyboard keyboard;
        string initialText;
        Action<string> onDone;

        public bool IsOpen { get { return keyboard != null; } }

        /// <summary>
        /// Opens the keyboard. <paramref name="done"/> receives the text when the wearer confirms;
        /// it is not called if they cancel. Returns false if a keyboard is unavailable or already open.
        /// <paramref name="secure"/> asks the keyboard to hide what is typed.
        /// </summary>
        public bool Request(string initial, Action<string> done, int maxLength = 80, bool secure = false)
        {
            if (IsOpen || done == null || !TouchScreenKeyboard.isSupported) return false;
            keyboard = TouchScreenKeyboard.Open(initial ?? "", TouchScreenKeyboardType.Default, false, false, secure, false, "", maxLength);
            if (keyboard == null) return false;
            onDone = done;
            initialText = initial ?? "";
            return true;
        }

        public void Tick(HudTime now)
        {
            if (keyboard == null) return;
            var status = keyboard.status;
            if (status == TouchScreenKeyboard.Status.Visible) return;

            string text = keyboard.text;
            var callback = onDone;
            keyboard = null;
            onDone = null;
            // Some headset keyboards report LostFocus rather than Done when dismissed; keep what was
            // typed in that case instead of silently dropping it.
            bool accepted = status == TouchScreenKeyboard.Status.Done
                || (status == TouchScreenKeyboard.Status.LostFocus && !string.IsNullOrEmpty(text) && text != initialText);
            HudLog.Info("ui", "Keyboard closed with status " + status);
            if (accepted && callback != null) callback(text);
        }
    }
}
