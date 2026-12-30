// Port of the headset's TimerView and clock format: what the timer says at one moment.
import { limits } from "../contract.ts";
import type { PomodoroPhase, TimerMode } from "../contract.ts";
import type { Timer } from "../documents/timer.ts";
import { advance, elapsedMs, progress, remainingMs } from "./engine.ts";

export interface TimerView {
  mode: TimerMode;
  phase: PomodoroPhase;
  running: boolean;
  elapsedMs: number;
  /** 0 for the stopwatch. */
  remainingMs: number;
  /** The headset's clock reading: time left, or time elapsed on the stopwatch. */
  time: string;
  /** 0 to 1; 0 for the stopwatch. */
  progress: number;
  completedPomodoros: number;
  alertPending: boolean;
  /** How long ago the pending alert fell due; 0 without one. */
  overdueMs: number;
  /** The mode, and the phase or state where it matters. */
  caption: string;
  /** Completed work sessions or the countdown's name; empty when there is none. */
  detail: string;
  primaryLabel: "Start" | "Pause" | "Resume";
  /** A running countdown is about to end. */
  urgent: boolean;
  canReset: boolean;
  /** An untouched countdown, whose length can be changed without losing anything. */
  canSetLength: boolean;
  /** The countdown length, e.g. "5 min". */
  length: string;
}

/** "MM:SS" under an hour, otherwise "H:MM:SS". Rounds down to whole seconds. */
export function formatClock(ms: number): string {
  const total = Math.floor(Math.max(0, ms) / 1000);
  const hours = Math.floor(total / 3600);
  const two = (value: number) => String(value).padStart(2, "0");
  const clock = `${two(Math.floor(total / 60) % 60)}:${two(total % 60)}`;
  return hours === 0 ? clock : `${hours}:${clock}`;
}

/** "5 min" for whole minutes, otherwise a clock reading. */
export function formatLength(ms: number): string {
  return ms % 60000 === 0 ? `${ms / 60000} min` : formatClock(ms);
}

/** Remaining time (rounded up) or stopwatch elapsed time (rounded down). */
export function displayTime(timer: Timer, now: number): string {
  if (timer.mode === "Stopwatch") return formatClock(elapsedMs(timer, now));
  return formatClock(Math.ceil(remainingMs(timer, now) / 1000) * 1000);
}

/** The view at `now`. Anything that has ended by then is shown as ended; nothing is to be stored. */
export function timerView(stored: Timer, now: number): TimerView {
  const t = advance(stored, now).timer;
  const countdown = t.mode === "Countdown";
  const pomodoro = t.mode === "Pomodoro";
  const untouched = !t.running && t.accumulatedMs === 0;
  const remaining = remainingMs(t, now);
  const finished = countdown && !t.running && !untouched && remaining === 0;
  const urgent = countdown && t.running && remaining < limits.timer.urgentMs;

  let caption: string;
  if (pomodoro) caption = t.phase === "Work" ? "Pomodoro, work" : "Pomodoro, break";
  else if (!countdown) caption = "Stopwatch";
  else caption = finished ? "Countdown, done" : urgent ? "Countdown, ending" : "Countdown";

  let detail = countdown ? t.label : "";
  if (pomodoro && t.completedPomodoros > 0) detail = `${t.completedPomodoros} done`;

  return {
    mode: t.mode,
    phase: t.phase,
    running: t.running,
    elapsedMs: elapsedMs(t, now),
    remainingMs: remaining,
    time: displayTime(t, now),
    progress: progress(t, now),
    completedPomodoros: t.completedPomodoros,
    alertPending: t.alertPending,
    overdueMs: t.alertPending ? Math.max(0, now - t.alertDueUtcMs) : 0,
    caption,
    detail,
    primaryLabel: t.running ? "Pause" : untouched || finished ? "Start" : "Resume",
    urgent,
    canReset: !untouched || (pomodoro && t.phase === "Break"),
    canSetLength: countdown && untouched,
    length: formatLength(t.durationMs),
  };
}
