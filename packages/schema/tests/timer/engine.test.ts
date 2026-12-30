// The first part mirrors apps/vr/Assets/Hud/Tests/TimerEngineTests.cs.
import { describe, expect, it } from "vitest";
import { cleanTimer, defaultTimer, timerSchema } from "../../src/documents/timer.ts";
import type { Timer } from "../../src/documents/timer.ts";
import {
  acknowledge, advance, elapsedMs, pause, progress, remainingMs, reset,
  setCountdown, setLabel, setMode, setPomodoro, start,
} from "../../src/timer/engine.ts";
import type { TimerEdit } from "../../src/timer/engine.ts";

const T0 = 1700000000000;
const Sec = 1000;
const Min = 60 * Sec;

function body(result: TimerEdit): Timer {
  if (!result.ok) throw new Error(`refused: ${result.refused}`);
  return result.timer;
}

const running = (mode: Timer["mode"]) => body(start({ ...defaultTimer(), mode }, T0));

describe("ported TimerEngine cases", () => {
  it("accumulates only running time", () => {
    let t = body(pause(running("Countdown"), T0 + 10 * Sec));
    expect(elapsedMs(t, T0 + Min)).toBe(10 * Sec);

    t = body(start(t, T0 + Min));
    expect(elapsedMs(t, T0 + Min + 5 * Sec)).toBe(15 * Sec);
    expect(remainingMs(t, T0 + Min + 5 * Sec)).toBe(5 * Min - 15 * Sec);
  });

  it("refuses a second start or pause without corrupting elapsed", () => {
    const t = running("Countdown");
    expect(start(t, T0 + 5 * Sec)).toEqual({ ok: false, refused: "already-running" });
    const paused = body(pause(t, T0 + 8 * Sec));
    expect(pause(paused, T0 + 20 * Sec)).toEqual({ ok: false, refused: "not-running" });
    expect(elapsedMs(paused, T0 + 30 * Sec)).toBe(8 * Sec);
  });

  it("finishes a countdown exactly once, with the overdue time", () => {
    const t = running("Countdown");
    expect(advance(t, T0 + 5 * Min - 1)).toMatchObject({ changed: false, event: "None" });

    const done = advance(t, T0 + 65 * Min);
    expect(done).toMatchObject({
      changed: true, automatic: true, event: "CountdownFinished", overdueMs: 60 * Min,
    });
    expect(done.timer).toMatchObject({ running: false, alertPending: true, alertDueUtcMs: T0 + 5 * Min });
    expect(remainingMs(done.timer, T0 + 65 * Min)).toBe(0);
    expect(progress(done.timer, T0 + 65 * Min)).toBe(1);
    expect(advance(done.timer, T0 + 66 * Min).event).toBe("None");
  });

  it("accounts for a pause in the finish time", () => {
    const paused = body(pause(running("Countdown"), T0 + 2 * Min));
    const done = advance(body(start(paused, T0 + 10 * Min)), T0 + 13 * Min + 2 * Sec);
    expect(done.overdueMs).toBe(2 * Sec);
    expect(done.timer.alertDueUtcMs).toBe(T0 + 13 * Min);
  });

  it("does not pause away an expired countdown", () => {
    expect(pause(running("Countdown"), T0 + 6 * Min)).toEqual({ ok: false, refused: "not-running" });
  });

  it("restarts a finished countdown from full", () => {
    const done = advance(running("Countdown"), T0 + 5 * Min).timer;
    const again = body(start(done, T0 + 7 * Min));
    expect(again).toMatchObject({ running: true, alertPending: false, alertDueUtcMs: 0 });
    expect(remainingMs(again, T0 + 7 * Min)).toBe(5 * Min);
    expect(advance(again, T0 + 12 * Min).event).toBe("CountdownFinished");
  });

  it("acknowledges an alert, and refuses when there is none", () => {
    const done = advance(running("Countdown"), T0 + 5 * Min).timer;
    const seen = body(acknowledge(done, T0 + 6 * Min));
    expect(seen).toMatchObject({ alertPending: false, alertDueUtcMs: T0 + 5 * Min });
    expect(acknowledge(seen, T0 + 6 * Min)).toEqual({ ok: false, refused: "no-alert" });
  });

  it("flips Pomodoro phases anchored at the phase end", () => {
    const first = advance(running("Pomodoro"), T0 + 25 * Min + 3 * Sec);
    expect(first).toMatchObject({ event: "PomodoroPhaseChanged", overdueMs: 3 * Sec });
    expect(first.timer).toMatchObject({
      phase: "Break", running: true, alertPending: true, completedPomodoros: 1, anchorUtcMs: T0 + 25 * Min,
    });
    expect(remainingMs(first.timer, T0 + 25 * Min + 3 * Sec)).toBe(5 * Min - 3 * Sec);
    expect(advance(first.timer, T0 + 26 * Min).event).toBe("None");
    expect(advance(first.timer, T0 + 30 * Min).timer).toMatchObject({ phase: "Work", completedPomodoros: 1 });
  });

  it("catches up through several phases in one call", () => {
    const result = advance(running("Pomodoro"), T0 + 87 * Min);
    expect(result.overdueMs).toBe(2 * Min);
    expect(result.timer).toMatchObject({
      phase: "Break", completedPomodoros: 3, anchorUtcMs: T0 + 85 * Min, alertDueUtcMs: T0 + 85 * Min,
    });
    expect(remainingMs(result.timer, T0 + 87 * Min)).toBe(3 * Min);
  });

  it("treats zero-length phases as one second", () => {
    const t: Timer = {
      ...defaultTimer(), mode: "Pomodoro", workMs: 0, breakMs: -5, running: true, anchorUtcMs: T0,
    };
    expect(advance(t, T0 + 3 * Sec).timer).toMatchObject({
      phase: "Break", completedPomodoros: 2, anchorUtcMs: T0 + 3 * Sec,
    });
  });

  it("never finishes a stopwatch", () => {
    const later = T0 + 90 * Min + 999;
    const t = running("Stopwatch");
    expect(advance(t, later).event).toBe("None");
    expect(remainingMs(t, later)).toBe(0);
    expect(progress(t, later)).toBe(0);
  });

  it("resets to work and keeps the count", () => {
    const rest = advance(running("Pomodoro"), T0 + 26 * Min).timer;
    const t = body(reset(rest, T0 + 27 * Min));
    expect(t).toMatchObject({ running: false, alertPending: false, phase: "Work", completedPomodoros: 1 });
    expect(elapsedMs(t, T0 + 30 * Min)).toBe(0);
  });

  it("resets on a mode or length change", () => {
    const watch = body(setMode(running("Countdown"), T0 + Min, "Stopwatch"));
    expect(watch).toMatchObject({ mode: "Stopwatch", running: false, accumulatedMs: 0 });
    const set = body(setCountdown(body(start(watch, T0 + Min)), T0 + 2 * Min, 10 * Min));
    expect(set).toMatchObject({ mode: "Countdown", durationMs: 10 * Min, running: false });
    expect(remainingMs(set, T0 + 3 * Min)).toBe(10 * Min);
  });

  it("gives the elapsed fraction", () => {
    expect(progress(running("Countdown"), T0 + 150 * Sec)).toBe(0.5);
  });

  it("never goes negative when the clock goes backwards", () => {
    const t = running("Countdown");
    expect(elapsedMs(t, T0 - Min)).toBe(0);
    expect(remainingMs(t, T0 - Min)).toBe(5 * Min);
    expect(advance(t, T0 - Min).event).toBe("None");
    expect(body(pause(t, T0 - Min)).accumulatedMs).toBe(0);
  });
});

describe("edits from the PC", () => {
  it("treats an ended countdown as ended before the action", () => {
    const again = body(start(running("Countdown"), T0 + 9 * Min));
    expect(again).toMatchObject({ running: true, anchorUtcMs: T0 + 9 * Min, accumulatedMs: 0 });
    expect(again.alertPending).toBe(false);
  });

  it("lets an ended countdown be acknowledged before it was stored as ended", () => {
    const seen = body(acknowledge(running("Countdown"), T0 + 9 * Min));
    expect(seen).toMatchObject({ running: false, alertPending: false });
  });

  it("reports whether the action itself changed anything", () => {
    const ran = setLabel(running("Countdown"), T0 + 9 * Min, "");
    expect(ran).toMatchObject({ ok: true, changed: false });
    expect(setLabel(defaultTimer(), T0, "Glue")).toMatchObject({ ok: true, changed: true });
  });

  it("clamps lengths and the label to the contract limits", () => {
    expect(body(setCountdown(defaultTimer(), T0, 1)).durationMs).toBe(1000);
    expect(body(setCountdown(defaultTimer(), T0, 1e12)).durationMs).toBe(86400000);
    expect(body(setCountdown(defaultTimer(), T0, Number.NaN)).durationMs).toBe(300000);
    expect(body(setPomodoro(defaultTimer(), T0, 0, 1e12))).toMatchObject({ workMs: 1000, breakMs: 86400000 });
    expect(body(setLabel(defaultTimer(), T0, `a\n${"b".repeat(60)}`)).label).toHaveLength(40);
  });

  it("can start a countdown as it sets it", () => {
    const t = body(setCountdown(defaultTimer(), T0, Min, true));
    expect(t).toMatchObject({ running: true, anchorUtcMs: T0, durationMs: Min });
  });

  it("refuses new Pomodoro lengths only while a Pomodoro is in use", () => {
    const refused = { ok: false, refused: "pomodoro-in-use" };
    expect(setPomodoro(running("Pomodoro"), T0 + Sec, Min, Min)).toEqual(refused);
    const paused = body(pause(running("Pomodoro"), T0 + Sec));
    expect(setPomodoro(paused, T0 + Min, Min, Min)).toEqual(refused);
    expect(setPomodoro(running("Countdown"), T0 + Sec, Min, Min).ok).toBe(true);
  });

  it("never changes its input", () => {
    const t = Object.freeze(running("Pomodoro"));
    const before = { ...t };
    advance(t, T0 + 87 * Min);
    reset(t, T0 + Min);
    pause(t, T0 + Min);
    expect(t).toEqual(before);
  });

  it("advances idempotently at one instant", () => {
    for (const mode of ["Countdown", "Pomodoro"] as const) {
      const once = advance(running(mode), T0 + 87 * Min);
      const twice = advance(once.timer, T0 + 87 * Min);
      expect(twice.changed).toBe(false);
      expect(twice.timer).toBe(once.timer);
    }
  });

  it("produces bodies that cleaning leaves alone, also for a fractional now", () => {
    const now = T0 + 0.6;
    const results = [
      body(start(defaultTimer(), now)),
      body(pause(running("Stopwatch"), T0 + 1234.4)),
      body(setCountdown(defaultTimer(), now, 1500.7, true)),
      advance(running("Countdown"), T0 + 9 * Min).timer,
      advance(running("Pomodoro"), T0 + 87 * Min).timer,
    ];
    for (const result of results) {
      expect(cleanTimer(result)).toEqual(result);
      expect(timerSchema.parse(result)).toEqual(result);
      expect(advance(cleanTimer(result), T0 + 99 * Min)).toEqual(advance(result, T0 + 99 * Min));
    }
  });
});
