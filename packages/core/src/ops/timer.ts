// The shared timer, changed only through TimerEngine (protocol 8).
import {
  limits,
  pomodoroPhaseSchema,
  timerModeSchema,
} from "@quest3hud/schema/contract";
import { defaultTimer, timerSchema } from "@quest3hud/schema/documents/timer";
import type { Timer } from "@quest3hud/schema/documents/timer";
import { TIMER_DOC_ID } from "@quest3hud/schema/ids";
import { timerAlertText } from "@quest3hud/schema/timer/alertText";
import * as engine from "@quest3hud/schema/timer/engine";
import type { TimerEdit, TimerRefusal } from "@quest3hud/schema/timer/engine";
import { timerView } from "@quest3hud/schema/timer/view";
import { z } from "zod";
import type { OpContext } from "./context.ts";
import { OpError } from "./errors.ts";
import { defineOp, defineOps } from "./types.ts";

const MIN_MS = limits.timer.minLengthMs;
const MAX_MS = limits.timerMaxLengthMs;

/**
 * Milliseconds of a length written as "90" (seconds), "5m", "1h30m", "45 s", "25:00" or
 * "1:30:00"; null when it is none of these. Does not check the timer's limits.
 */
export function parseDuration(text: string): number | null {
  const value = text.trim().toLowerCase();
  if (/^\d+$/.test(value)) return Number(value) * 1000;

  const clock = /^(?:(\d+):([0-5]\d)|(\d+)):([0-5]\d)$/.exec(value);
  if (clock) {
    const [, hours = "0", minutes, minutesOnly, seconds] = clock;
    return ((Number(hours) * 60 + Number(minutes ?? minutesOnly)) * 60 + Number(seconds)) * 1000;
  }

  const units = /^(?:(\d+)\s*h)?\s*(?:(\d+)\s*m(?:in)?)?\s*(?:(\d+)\s*s)?$/.exec(value);
  if (!value || !units) return null;
  const [, hours = "0", minutes = "0", seconds = "0"] = units;
  return ((Number(hours) * 60 + Number(minutes)) * 60 + Number(seconds)) * 1000;
}

function toMs(length: number | string): number | null {
  return typeof length === "number" ? Math.round(length * 1000) : parseDuration(length);
}

function lengthInput(what: string) {
  return z
    .union([z.number(), z.string()])
    .refine((value) => {
      const ms = toMs(value);
      return ms !== null && ms >= MIN_MS && ms <= MAX_MS;
    }, `Give ${MIN_MS / 1000} to ${MAX_MS / 1000} seconds, or a length such as "5m", "25:00" or "1h30m"`)
    .describe(`${what}: a number of seconds, or a text such as "5m", "25:00" or "1h30m"`);
}

const timerStateSchema = z.object({
  /** As saved. A countdown that has since ended may still say it is running. */
  timer: timerSchema,
  /** What the timer says now. */
  display: z.object({
    mode: timerModeSchema,
    phase: pomodoroPhaseSchema,
    running: z.boolean(),
    elapsedMs: z.number(),
    remainingMs: z.number(),
    time: z.string(),
    progress: z.number(),
    completedPomodoros: z.number(),
    alertPending: z.boolean(),
    overdueMs: z.number(),
    caption: z.string(),
    detail: z.string(),
    primaryLabel: z.enum(["Start", "Pause", "Resume"]),
    urgent: z.boolean(),
    canReset: z.boolean(),
    canSetLength: z.boolean(),
    length: z.string(),
    alert: z.object({ title: z.string(), message: z.string() }).nullable(),
  }),
});

function timerState(timer: Timer, now: number) {
  const current = engine.advance(timer, now).timer;
  const alert = current.alertPending ? timerAlertText(current, now) : null;
  return { timer, display: { ...timerView(timer, now), alert } };
}

async function readTimer(ctx: OpContext): Promise<Timer> {
  return (await ctx.store.get<Timer>(TIMER_DOC_ID))?.body ?? defaultTimer();
}

const refusals: Record<TimerRefusal, string> = {
  "already-running": "The timer is already running.",
  "not-running": "The timer is not running.",
  "pomodoro-in-use": "Reset the Pomodoro before changing its lengths.",
  "no-alert": "There is no timer alert to dismiss.",
};

/** Runs one engine edit on the stored timer, and saves only what the edit itself changed. */
async function change(ctx: OpContext, edit: (timer: Timer, now: number) => TimerEdit) {
  const stored = await readTimer(ctx);
  const now = ctx.clock.now();
  const result = edit(stored, now);
  if (!result.ok) throw new OpError("refused", refusals[result.refused]);
  if (!result.changed) return timerState(stored, now);
  await ctx.store.commit([{ id: TIMER_DOC_ID, body: result.timer }]);
  return timerState(result.timer, now);
}

/** An edit that takes no input. */
function action<const N extends `timer.${string}`>(
  name: N,
  summary: string,
  edit: (timer: Timer, now: number) => TimerEdit,
) {
  return defineOp({
    name,
    summary,
    input: z.object({}),
    output: timerStateSchema,
    mutates: true,
    destructive: false,
    run: (ctx) => change(ctx, edit),
  });
}

export const timerOps = defineOps(
  defineOp({
    name: "timer.get",
    summary: "Read the headset timer: its saved state and what it shows now.",
    input: z.object({}),
    output: timerStateSchema,
    mutates: false,
    destructive: false,
    run: async (ctx) => timerState(await readTimer(ctx), ctx.clock.now()),
  }),

  action("timer.start", "Start or resume the timer.", engine.start),
  action("timer.pause", "Pause the running timer.", engine.pause),
  action("timer.reset", "Stop the timer and set it back to zero.", engine.reset),
  action("timer.acknowledge", "Dismiss the timer's alert.", engine.acknowledge),

  defineOp({
    name: "timer.setMode",
    summary: "Switch the timer to countdown, stopwatch or Pomodoro, which stops and resets it.",
    input: z.object({ mode: timerModeSchema.describe("The kind of timer") }),
    output: timerStateSchema,
    mutates: true,
    destructive: false,
    run: (ctx, { mode }) => change(ctx, (timer, now) => engine.setMode(timer, now, mode)),
  }),

  defineOp({
    name: "timer.setCountdown",
    summary: "Set a countdown of a given length, and optionally start it.",
    input: z.object({
      duration: lengthInput("Length of the countdown"),
      start: z.boolean().optional().describe("Start counting down at once"),
    }),
    output: timerStateSchema,
    mutates: true,
    destructive: false,
    run: (ctx, { duration, start }) =>
      change(ctx, (timer, now) => engine.setCountdown(timer, now, toMs(duration)!, start)),
  }),

  defineOp({
    name: "timer.setLabel",
    summary: "Name the countdown.",
    input: z.object({
      label: z
        .string()
        .describe(
          `The name, cut to ${limits.timerLabelMaxLength} characters; empty to remove it`,
        ),
    }),
    output: timerStateSchema,
    mutates: true,
    destructive: false,
    run: (ctx, { label }) => change(ctx, (timer, now) => engine.setLabel(timer, now, label)),
  }),

  defineOp({
    name: "timer.setPomodoro",
    summary: "Set the lengths of Pomodoro work and break sessions.",
    input: z.object({
      work: lengthInput("Length of a work session"),
      break: lengthInput("Length of a break"),
    }),
    output: timerStateSchema,
    mutates: true,
    destructive: false,
    run: (ctx, input) =>
      change(ctx, (timer, now) =>
        engine.setPomodoro(timer, now, toMs(input.work)!, toMs(input.break)!),
      ),
  }),
);
