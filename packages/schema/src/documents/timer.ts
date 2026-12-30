// `timer` (protocol 5.5): TimerState without `defaultModeKey`, which stays on the headset.
import { z } from "zod";
import { defaults, limits, pomodoroPhaseSchema, timerModeSchema } from "../contract.ts";
import type { PomodoroPhase, TimerMode } from "../contract.ts";
import { flat } from "../text.ts";
import { cleanInteger, lineSchema } from "./shared.ts";

const MIN_LENGTH_MS = limits.timer.minLengthMs;
const MAX_LENGTH_MS = limits.timerMaxLengthMs;
const MAX_COUNT = 2147483647;

const lengthSchema = z.int().min(MIN_LENGTH_MS).max(MAX_LENGTH_MS);
const timeSchema = z.int().min(0);

export const timerSchema = z.object({
  mode: timerModeSchema,
  running: z.boolean(),
  durationMs: lengthSchema,
  anchorUtcMs: timeSchema,
  accumulatedMs: timeSchema,
  label: lineSchema(limits.timerLabelMaxLength),
  phase: pomodoroPhaseSchema,
  workMs: lengthSchema,
  breakMs: lengthSchema,
  completedPomodoros: z.int().min(0).max(MAX_COUNT),
  alertPending: z.boolean(),
  alertDueUtcMs: timeSchema,
});

export type Timer = z.output<typeof timerSchema>;

export function defaultTimer(): Timer {
  const timer = defaults.timer;
  return { ...timer, mode: timer.mode as TimerMode, phase: timer.phase as PomodoroPhase };
}

export function cleanTimer(timer: Timer): Timer {
  const fallback = defaultTimer();
  const length = (value: number, or: number) => cleanInteger(value, MIN_LENGTH_MS, MAX_LENGTH_MS, or);
  const time = (value: number) => cleanInteger(value, 0, Number.MAX_SAFE_INTEGER, 0);
  return {
    mode: timer.mode,
    running: timer.running,
    durationMs: length(timer.durationMs, fallback.durationMs),
    anchorUtcMs: time(timer.anchorUtcMs),
    accumulatedMs: time(timer.accumulatedMs),
    label: flat(timer.label, limits.timerLabelMaxLength),
    phase: timer.phase,
    workMs: length(timer.workMs, fallback.workMs),
    breakMs: length(timer.breakMs, fallback.breakMs),
    completedPomodoros: cleanInteger(timer.completedPomodoros, 0, MAX_COUNT, 0),
    alertPending: timer.alertPending,
    alertDueUtcMs: time(timer.alertDueUtcMs),
  };
}
