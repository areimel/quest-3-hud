using System;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using HudUi = Hud.Ui;

namespace Hud
{
    /// <summary>The shared countdown, stopwatch or Pomodoro. <see cref="TimerService"/> runs it.</summary>
    public sealed class TimersWidget : WidgetBase
    {
        const long UrgentMs = 10000;
        const float ButtonHeight = 24f;
        const float StripTimeWidth = 76f, StripLongTimeWidth = 104f;

        TimerService timers;
        TMP_Text title, info, time, startLabel, presetLabel;
        HudBar bar;
        Button preset;

        // What is on screen, so text is only assigned when it changes.
        long shownSeconds, shownDuration;
        TimerMode shownMode;
        PomodoroPhase shownPhase;
        int shownCompleted;
        string shownLabel;
        bool shownRunning, shownUrgent, fresh;

        protected override void Build()
        {
            timers = Ctx.Service<TimerService>();
            ApplyDefaultMode();

            if (Ctx.Size == SlotSize.Strip) BuildStrip();
            else if (Ctx.Size == SlotSize.Edge) BuildEdge();
            else BuildCorner();

            fresh = true;
            Tick(HudTime.Now);
        }

        void BuildStrip()
        {
            var row = Ui.Row(Root, 4f, TextAnchor.MiddleCenter);
            var heading = Ui.Column(row, 0f, TextAnchor.MiddleLeft);
            HudUi.Layout(heading, width: 76f, flexWidth: 0f);
            title = Ui.Label(heading, "", TextStyle.Title);
            info = Ui.Label(heading, "", TextStyle.Small);
            time = Ui.Label(row, "", TextStyle.Value, TextAlignmentOptions.Center);
            AddBar(row);
            AddStartButton(row, 46f);
            AddResetButton(row, 46f);
            AddModeButton(row, 42f);
            AddPresetButton(row, 48f);
        }

        void BuildCorner()
        {
            var column = Ui.Column(Root, 4f, TextAnchor.MiddleLeft);
            var top = Ui.Row(column, 8f);
            title = Ui.Label(top, "", TextStyle.Title);
            info = Ui.Label(top, "", TextStyle.Small);
            time = Ui.Label(column, "", TextStyle.Hero, TextAlignmentOptions.Center);
            AddBar(column);
            var buttons = Ui.Row(column, 5f, TextAnchor.MiddleCenter);
            AddStartButton(buttons, 58f);
            AddResetButton(buttons, 58f);
            AddModeButton(buttons, 58f);
            AddPresetButton(buttons, 58f);
        }

        void BuildEdge()
        {
            var column = Ui.Column(Root, 8f, TextAnchor.MiddleCenter);
            title = Ui.Label(column, "", TextStyle.Title, TextAlignmentOptions.Center);
            info = Ui.Label(column, "", TextStyle.Small, TextAlignmentOptions.Center);
            time = Ui.Label(column, "", TextStyle.Hero, TextAlignmentOptions.Center);
            AddBar(column);
            var first = Ui.Row(column, 8f, TextAnchor.MiddleCenter);
            AddStartButton(first, 80f);
            AddResetButton(first, 80f);
            var second = Ui.Row(column, 8f, TextAnchor.MiddleCenter);
            AddModeButton(second, 80f);
            AddPresetButton(second, 80f);
        }

        void AddBar(Transform parent)
        {
            bar = Ui.Bar(parent);
            // A segmented bar is itself a layout group and would otherwise stretch to fill the height.
            HudUi.Layout(bar.Root, flexHeight: 0f);
        }

        Button AddButton(Transform parent, string label, float width, Action onClick, bool emphasised = false)
        {
            var button = Ui.Button(parent, label, () => { onClick(); Tick(HudTime.Now); }, emphasised);
            // Fixed size, so a changing label does not shift its neighbours.
            HudUi.Layout(button, width: width, height: ButtonHeight);
            return button;
        }

        void AddStartButton(Transform parent, float width)
        {
            startLabel = AddButton(parent, "Start", width, timers.Toggle, true).GetComponentInChildren<TMP_Text>();
        }

        void AddResetButton(Transform parent, float width) { AddButton(parent, "Reset", width, timers.Reset); }

        void AddModeButton(Transform parent, float width) { AddButton(parent, "Mode", width, NextMode); }

        void AddPresetButton(Transform parent, float width)
        {
            preset = AddButton(parent, "", width, timers.NextPreset);
            presetLabel = preset.GetComponentInChildren<TMP_Text>();
        }

        void NextMode()
        {
            var mode = timers.State.Mode;
            timers.SetMode(mode == TimerMode.Countdown ? TimerMode.Stopwatch
                : mode == TimerMode.Stopwatch ? TimerMode.Pomodoro : TimerMode.Countdown);
        }

        /// <summary>The placement's "mode" option applies only to an untouched timer.</summary>
        void ApplyDefaultMode()
        {
            TimerMode mode;
            var state = timers.State;
            if (state.Running || state.AccumulatedMs != 0) return;
            if (!Enum.TryParse(Ctx.Placement.Option("mode", ""), true, out mode)) return;
            if (Enum.IsDefined(typeof(TimerMode), mode) && mode != state.Mode) timers.SetMode(mode);
        }

        public override void Tick(HudTime now)
        {
            var state = timers.State;
            long remaining = TimerEngine.RemainingMs(state, now.UtcMs);
            long seconds = state.Mode == TimerMode.Stopwatch
                ? TimerEngine.ElapsedMs(state, now.UtcMs) / 1000
                : (remaining + 999) / 1000;
            bool urgent = state.Mode == TimerMode.Countdown && state.Running && remaining < UrgentMs;

            if (fresh || state.Mode != shownMode || state.Phase != shownPhase
                || state.CompletedPomodoros != shownCompleted || state.Label != shownLabel)
            {
                title.text = state.Mode.ToString().ToUpperInvariant();
                info.text = state.Mode == TimerMode.Pomodoro
                    ? (state.Phase == PomodoroPhase.Work ? "WORK " : "BREAK ") + state.CompletedPomodoros + " done"
                    : state.Label ?? "";
                preset.gameObject.SetActive(state.Mode == TimerMode.Countdown);
            }

            if (fresh || seconds != shownSeconds || state.Mode != shownMode)
            {
                string text = TimerEngine.DisplayTime(state, now.UtcMs);
                time.text = text;
                if (Ctx.Size == SlotSize.Strip)
                    HudUi.Layout(time, width: text.Length > 5 ? StripLongTimeWidth : StripTimeWidth);
            }

            if (fresh || state.Running != shownRunning) startLabel.text = state.Running ? "Pause" : "Start";

            if (fresh || state.DurationMs != shownDuration)
                presetLabel.text = state.DurationMs % 60000 == 0
                    ? state.DurationMs / 60000 + " MIN"
                    : TimerEngine.FormatClock(state.DurationMs);

            if (fresh || urgent != shownUrgent)
            {
                time.color = urgent ? Ui.Alert : Ui.Text;
                bar.SetColor(urgent ? Ui.Alert : Ui.Primary);
            }
            // Zero for the stopwatch, which leaves the bar empty.
            bar.Set(TimerEngine.Progress(state, now.UtcMs));

            fresh = false;
            shownSeconds = seconds;
            shownDuration = state.DurationMs;
            shownMode = state.Mode;
            shownPhase = state.Phase;
            shownCompleted = state.CompletedPomodoros;
            shownLabel = state.Label;
            shownRunning = state.Running;
            shownUrgent = urgent;
        }
    }
}
