// Mirrors the view and alert cases of apps/vr/Assets/Hud/Tests/TimerEngineTests.cs.
import { describe, expect, it } from "vitest";
import { defaultTimer } from "../../src/documents/timer.ts";
import type { Timer } from "../../src/documents/timer.ts";
import { ago, timerAlertText } from "../../src/timer/alertText.ts";
import { advance } from "../../src/timer/engine.ts";
import { displayTime, formatClock, formatLength, timerView } from "../../src/timer/view.ts";

const T0 = 1700000000000;
const Sec = 1000;
const Min = 60 * Sec;

const running = (mode: Timer["mode"], extra: Partial<Timer> = {}): Timer => ({
  ...defaultTimer(), mode, running: true, anchorUtcMs: T0, ...extra,
});

describe("clock text", () => {
  it("floors and switches at one hour", () => {
    expect([0, -5000, 59999, 60 * Min - 1, 60 * Min].map(formatClock))
      .toEqual(["00:00", "00:00", "00:59", "59:59", "1:00:00"]);
  });

  it("rounds remaining time up to whole seconds", () => {
    const t = running("Countdown", { durationMs: Min });
    expect([1, 800, Sec, Min - 1, Min].map((at) => displayTime(t, T0 + at)))
      .toEqual(["01:00", "01:00", "00:59", "00:01", "00:00"]);
  });

  it("counts a stopwatch up", () => {
    expect(displayTime(running("Stopwatch"), T0 + 90 * Min + 999)).toBe("1:30:00");
  });

  it("names a length", () => {
    expect(formatLength(5 * Min)).toBe("5 min");
    expect(formatLength(90 * Sec)).toBe("01:30");
  });
});

describe("timerView", () => {
  it("offers the controls that fit the state", () => {
    expect(timerView(defaultTimer(), T0)).toMatchObject({
      primaryLabel: "Start", caption: "Countdown", time: "05:00", length: "5 min",
      canSetLength: true, canReset: false,
    });
    expect(timerView(running("Countdown"), T0 + Min)).toMatchObject({
      primaryLabel: "Pause", running: true, canSetLength: false, progress: 0.2,
    });
    const paused = { ...defaultTimer(), accumulatedMs: Min };
    expect(timerView(paused, T0 + 2 * Min)).toMatchObject({
      primaryLabel: "Resume", canReset: true, canSetLength: false,
    });
  });

  it("marks an ending and a finished countdown without changing the stored body", () => {
    const t = Object.freeze(running("Countdown", { label: "Glue" }));
    expect(timerView(t, T0 + 5 * Min - 9 * Sec)).toMatchObject({
      urgent: true, caption: "Countdown, ending", detail: "Glue", alertPending: false, overdueMs: 0,
    });
    expect(timerView(t, T0 + 6 * Min)).toMatchObject({
      urgent: false, running: false, caption: "Countdown, done", primaryLabel: "Start",
      canReset: true, alertPending: true, overdueMs: Min, remainingMs: 0,
    });
  });

  it("describes Pomodoro phases and sessions", () => {
    const t = running("Pomodoro");
    expect(timerView(t, T0)).toMatchObject({ caption: "Pomodoro, work", detail: "" });
    expect(timerView(t, T0 + 25 * Min)).toMatchObject({
      caption: "Pomodoro, break", detail: "1 done", phase: "Break",
    });
  });
});

describe("alert text", () => {
  it("says how late a countdown is", () => {
    const done = advance(running("Countdown"), T0 + 5 * Min).timer;
    expect(timerAlertText(done, T0 + 5 * Min)).toEqual({ title: "Timer", message: "Time's up" });
    expect(timerAlertText(done, T0 + 7 * Min))
      .toEqual({ title: "Timer overdue", message: "Ended 2 min ago" });
    expect(timerAlertText({ ...done, label: "Glue" }, T0 + 7 * Min).message).toBe("Glue ended 2 min ago");
    expect(ago(65 * Min)).toBe("1 h 5 min ago");
  });

  it("names the next Pomodoro phase", () => {
    const rest = advance(running("Pomodoro"), T0 + 25 * Min).timer;
    expect(timerAlertText(rest, T0 + 25 * Min)).toEqual({ title: "Pomodoro", message: "Break time" });
    expect(timerAlertText(rest, T0 + 26 * Min))
      .toEqual({ title: "Pomodoro overdue", message: "Break time - 1 min ago" });
  });
});
