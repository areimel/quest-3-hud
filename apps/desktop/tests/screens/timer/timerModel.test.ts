import { describe, expect, it } from "vitest";
import { defaultTimer } from "@quest3hud/schema/documents/timer";
import { countdownPresets, lengthText, liveTimer, nextTickMs, refusalText, startsCountdown, timerControls, timerDescription } from "../../../renderer/screens/timer/timerModel";

const T = 1_800_000_000_000;
const idle = defaultTimer();
const running = { ...idle, running: true, anchorUtcMs: T };

describe("liveTimer", () => {
  it("computes the reading from the wall clock", () => {
    expect(liveTimer(running, T + 1500).view.time).toBe("04:59");
    expect(liveTimer(running, T + 60_000).view.time).toBe("04:00");
  });
  it("shows the alert of a countdown that ended unsaved", () => {
    expect(liveTimer(running, T + idle.durationMs - 1).alert).toBeNull();
    const ended = liveTimer(running, T + idle.durationMs);
    expect(ended.view.running).toBe(false);
    expect(ended.alert).toEqual({ title: "Timer", message: "Time's up" });
  });
});

describe("timerControls", () => {
  it("offers only start on an untouched timer", () => {
    expect(timerControls(idle, T)).toMatchObject({ start: true, startLabel: "Start", pause: false, reset: false });
  });
  it("offers pause and reset while running", () => {
    expect(timerControls(running, T + 1000)).toMatchObject({ start: false, pause: true, reset: true });
  });
  it("offers resume when paused", () => {
    const paused = { ...idle, accumulatedMs: 1000 };
    expect(timerControls(paused, T)).toMatchObject({ start: true, startLabel: "Resume", pause: false, reset: true });
  });
  it("offers start and reset once a countdown has ended", () => {
    expect(timerControls(running, T + idle.durationMs)).toMatchObject({ start: true, startLabel: "Start", pause: false, reset: true });
  });
  it("locks Pomodoro lengths during a session", () => {
    const pomodoro = { ...idle, mode: "Pomodoro" as const };
    expect(timerControls(pomodoro, T).setPomodoro).toBe(true);
    expect(timerControls({ ...pomodoro, accumulatedMs: 5 }, T).setPomodoro).toBe(false);
    expect(timerControls({ ...pomodoro, running: true, anchorUtcMs: T }, T).setPomodoro).toBe(false);
    expect(timerControls(running, T).setPomodoro).toBe(true);
  });
});

describe("helpers", () => {
  it("ticks on the timer's next second", () => {
    expect(nextTickMs(running, T + 1300)).toBe(700);
    expect(nextTickMs(idle, T)).toBe(1000);
  });
  it("formats lengths and presets", () => {
    expect(lengthText(1_500_000)).toBe("25:00");
    expect(countdownPresets[0]).toEqual({ seconds: 60, label: "1 min" });
  });
  it("drops the field name of a length refusal", () => {
    expect(refusalText("duration: Give a length")).toBe("Give a length");
  });
});

describe("setting a length", () => {
  it("restarts a running countdown and leaves a stopped one stopped", () => {
    expect(startsCountdown(false, true)).toBe(true);
    expect(startsCountdown(false, false)).toBe(false);
    expect(startsCountdown(true, false)).toBe(true);
  });
});

describe("switching mode", () => {
  it("asks only when there is something to lose", () => {
    expect(timerControls(idle, T).modeNeedsConfirm).toBe(false);
    expect(timerControls(running, T).modeNeedsConfirm).toBe(true);
    expect(timerControls({ ...idle, accumulatedMs: 1 }, T).modeNeedsConfirm).toBe(true);
    expect(timerControls(running, T + idle.durationMs).modeNeedsConfirm).toBe(true);
  });
});

it("says whether changes reach the headset", () => {
  expect(timerDescription("connected")).toContain("live");
  expect(timerDescription("offline")).toContain("reconnects");
  expect(timerDescription("unpaired")).toContain("No headset is paired");
  expect(timerDescription("unknown")).not.toContain("live");
});
