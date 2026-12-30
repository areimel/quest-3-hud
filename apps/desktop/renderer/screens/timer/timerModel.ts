// What the Timer screen shows and allows at one moment. `now` is the PC's clock, which is link time.
import { limits } from "@quest3hud/schema/contract";
import type { Timer } from "@quest3hud/schema/documents/timer";
import { timerAlertText } from "@quest3hud/schema/timer/alertText";
import { advance, elapsedMs } from "@quest3hud/schema/timer/engine";
import { formatClock, formatLength, timerView } from "@quest3hud/schema/timer/view";
import type { LinkStatus } from "../../data/linkModel";

/** The view and alert words at `now`, as `timer.get` computes them. */
export function liveTimer(timer: Timer, now: number) {
  const current = advance(timer, now).timer;
  return {
    view: timerView(timer, now),
    alert: current.alertPending ? timerAlertText(current, now) : null,
  };
}

/** Which actions the operations would accept at `now`. */
export function timerControls(timer: Timer, now: number) {
  const current = advance(timer, now).timer;
  const view = timerView(timer, now);
  return {
    start: !current.running,
    startLabel: view.primaryLabel === "Resume" ? "Resume" : "Start",
    pause: current.running,
    reset: view.canReset || current.alertPending,
    setPomodoro: !(current.mode === "Pomodoro" && (current.running || current.accumulatedMs > 0)),
    /** Switching mode resets, which would lose a running or partly used timer. */
    modeNeedsConfirm: current.running || current.accumulatedMs > 0,
  };
}

/** Whether a countdown set now runs: asked for, or it replaces a running one. */
export const startsCountdown = (asked: boolean, running: boolean): boolean => asked || running;

export function timerDescription(link: LinkStatus["state"]): string {
  const shows = "The timer the headset shows.";
  if (link === "connected") return `${shows} Changes here reach it live.`;
  if (link === "offline") return `${shows} The headset gets your changes when it reconnects.`;
  if (link === "unpaired") return `${shows} No headset is paired yet.`;
  return shows;
}

/** Milliseconds until the reading next changes, so the display turns over with the timer's seconds. */
export function nextTickMs(timer: Timer, now: number): number {
  const current = advance(timer, now).timer;
  return current.running ? 1000 - (elapsedMs(current, now) % 1000) : 1000;
}

export const countdownPresets = limits.timer.presetsMs.map((ms) => ({
  seconds: ms / 1000,
  label: formatLength(ms),
}));

/** A stored length as text the operations read back. */
export const lengthText = (ms: number): string => formatClock(ms);

/** The operation's refusal without the name of the one field it concerns. */
export const refusalText = (message: string): string => message.replace(/^duration: /, "");
