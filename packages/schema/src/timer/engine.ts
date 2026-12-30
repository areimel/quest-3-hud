// Port of the headset's TimerEngine (Hud.Core), with the edit rules of protocol section 8.
// `now` is link time in Unix ms; nothing here reads a clock or changes its input.
import { limits } from "../contract.ts";
import type { TimerEventKind, TimerMode } from "../contract.ts";
import type { Timer } from "../documents/timer.ts";
import { cleanInteger } from "../documents/shared.ts";
import { flat } from "../text.ts";

const MIN_LENGTH_MS = limits.timer.minLengthMs;
const MAX_LENGTH_MS = limits.timerMaxLengthMs;
const MAX_COUNT = 2147483647;

export interface TimerAdvance {
  /** The input itself when nothing was due. */
  timer: Timer;
  changed: boolean;
  /** An automatic change in the sense of protocol 6.2. The PC never stores or sends one on its own. */
  automatic: boolean;
  event: TimerEventKind;
  /** How long ago the last countdown or phase ended; 0 without an event. */
  overdueMs: number;
}

export type TimerRefusal = "already-running" | "not-running" | "pomodoro-in-use" | "no-alert";

/**
 * `changed` is whether the action itself altered the body, after any countdown or phase that had
 * ended by `now` was applied. Only then is the body stored, with an ordinary (not automatic) revision.
 */
export type TimerEdit =
  | { ok: true; timer: Timer; changed: boolean }
  | { ok: false; refused: TimerRefusal };

/** Length of the countdown or current phase, never below the minimum. */
function lengthMs(t: Timer): number {
  const stored = t.mode !== "Pomodoro" ? t.durationMs : t.phase === "Work" ? t.workMs : t.breakMs;
  return Math.max(stored, MIN_LENGTH_MS);
}

export function elapsedMs(t: Timer, now: number): number {
  const sinceAnchor = t.running ? Math.max(0, now - t.anchorUtcMs) : 0;
  return Math.max(0, t.accumulatedMs + sinceAnchor);
}

/** Time left in the countdown or Pomodoro phase; 0 for the stopwatch. */
export function remainingMs(t: Timer, now: number): number {
  return t.mode === "Stopwatch" ? 0 : Math.max(0, lengthMs(t) - elapsedMs(t, now));
}

/** Elapsed share of the countdown or phase, 0 to 1; 0 for the stopwatch. */
export function progress(t: Timer, now: number): number {
  return t.mode === "Stopwatch" ? 0 : Math.min(1, elapsedMs(t, now) / lengthMs(t));
}

function flipPhase(t: Timer, phaseEnd: number): void {
  if (t.phase === "Work") {
    t.completedPomodoros = Math.min(MAX_COUNT, t.completedPomodoros + 1);
    t.phase = "Break";
  } else {
    t.phase = "Work";
  }
  t.accumulatedMs = 0;
  t.anchorUtcMs = Math.max(0, phaseEnd);
}

/** Moves a copy through every phase that has ended by `now`; returns when the last one ended. */
function advancePomodoro(t: Timer, firstEnd: number, now: number): number {
  let phaseEnd = firstEnd;
  flipPhase(t, phaseEnd);

  // Skip whole work+break cycles at once after a very long sleep.
  const cycle = Math.max(t.workMs, MIN_LENGTH_MS) + Math.max(t.breakMs, MIN_LENGTH_MS);
  const cycles = Math.trunc((now - phaseEnd) / cycle);
  if (cycles > 0) {
    phaseEnd += cycles * cycle;
    t.anchorUtcMs = Math.max(0, phaseEnd);
    t.completedPomodoros = Math.min(MAX_COUNT, t.completedPomodoros + cycles);
  }

  while (now - phaseEnd >= lengthMs(t)) {
    phaseEnd += lengthMs(t);
    flipPhase(t, phaseEnd);
  }
  return phaseEnd;
}

/** TimerEngine.Update: ends a countdown or turns Pomodoro phases that are due, and raises the alert. */
export function advance(timer: Timer, now: number): TimerAdvance {
  const length = lengthMs(timer);
  if (!timer.running || timer.mode === "Stopwatch" || elapsedMs(timer, now) < length) {
    return { timer, changed: false, automatic: false, event: "None", overdueMs: 0 };
  }

  const next = { ...timer };
  let finishedAt = timer.anchorUtcMs + (length - timer.accumulatedMs);
  let event: TimerEventKind;
  if (next.mode === "Countdown") {
    next.running = false;
    next.accumulatedMs = length;
    event = "CountdownFinished";
  } else {
    finishedAt = advancePomodoro(next, finishedAt, now);
    event = "PomodoroPhaseChanged";
  }
  next.alertPending = true;
  next.alertDueUtcMs = Math.max(0, finishedAt);
  return { timer: next, changed: true, automatic: true, event, overdueMs: now - finishedAt };
}

const alertCleared = { alertPending: false, alertDueUtcMs: 0 } as const;

function resetAt(t: Timer, now: number): Timer {
  return { ...t, ...alertCleared, running: false, accumulatedMs: 0, anchorUtcMs: now, phase: "Work" };
}

function startAt(t: Timer, now: number): Timer {
  const finished = t.mode === "Countdown" && t.accumulatedMs >= lengthMs(t);
  const from = finished ? { ...t, ...alertCleared, accumulatedMs: 0 } : t;
  return { ...from, running: true, anchorUtcMs: now };
}

/** Protocol section 8: advance a copy, apply one action, and say whether the action changed it. */
function edit(timer: Timer, now: number, action: (t: Timer, at: number) => Timer | TimerRefusal): TimerEdit {
  const at = Math.max(0, Math.round(now));
  const current = advance(timer, at).timer;
  const next = action(current, at);
  if (typeof next === "string") return { ok: false, refused: next };
  const changed = (Object.keys(next) as (keyof Timer)[]).some((key) => next[key] !== current[key]);
  return { ok: true, timer: { ...next }, changed };
}

function length(value: number, unchanged: number): number {
  return cleanInteger(value, MIN_LENGTH_MS, MAX_LENGTH_MS, unchanged);
}

/** Starts or resumes. A finished countdown starts again from full. */
export function start(timer: Timer, now: number): TimerEdit {
  return edit(timer, now, (t, at) => (t.running ? "already-running" : startAt(t, at)));
}

export function pause(timer: Timer, now: number): TimerEdit {
  return edit(timer, now, (t, at) =>
    t.running ? { ...t, running: false, accumulatedMs: elapsedMs(t, at) } : "not-running",
  );
}

/** Stops and zeroes. `completedPomodoros` is kept. */
export function reset(timer: Timer, now: number): TimerEdit {
  return edit(timer, now, resetAt);
}

export function setMode(timer: Timer, now: number, mode: TimerMode): TimerEdit {
  return edit(timer, now, (t, at) => resetAt({ ...t, mode }, at));
}

/** A countdown of this length (clamped to the limits), full; running when `startNow`. */
export function setCountdown(timer: Timer, now: number, durationMs: number, startNow = false): TimerEdit {
  return edit(timer, now, (t, at) => {
    const set = resetAt({ ...t, mode: "Countdown", durationMs: length(durationMs, t.durationMs) }, at);
    return startNow ? startAt(set, at) : set;
  });
}

export function setLabel(timer: Timer, now: number, label: string): TimerEdit {
  return edit(timer, now, (t) => ({ ...t, label: flat(label, limits.timerLabelMaxLength) }));
}

export function setPomodoro(timer: Timer, now: number, workMs: number, breakMs: number): TimerEdit {
  return edit(timer, now, (t) =>
    t.mode === "Pomodoro" && (t.running || t.accumulatedMs > 0)
      ? "pomodoro-in-use"
      : { ...t, workMs: length(workMs, t.workMs), breakMs: length(breakMs, t.breakMs) },
  );
}

/** Dismisses the alert. `alertDueUtcMs` stays, as on the headset. */
export function acknowledge(timer: Timer, now: number): TimerEdit {
  return edit(timer, now, (t) => (t.alertPending ? { ...t, alertPending: false } : "no-alert"));
}
