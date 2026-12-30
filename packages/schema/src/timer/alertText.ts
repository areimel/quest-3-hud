// Port of the headset's TimerAlertText: the words of a timer alert.
import { limits } from "../contract.ts";
import type { Timer } from "../documents/timer.ts";

export function ago(ms: number): string {
  const seconds = Math.floor(ms / 1000);
  if (seconds < 60) return `${seconds} s ago`;
  const minutes = Math.floor(seconds / 60);
  if (minutes < 60) return `${minutes} min ago`;
  return `${Math.floor(minutes / 60)} h ${minutes % 60} min ago`;
}

/** For a timer whose alert is pending (pass the body returned by `advance`). */
export function timerAlertText(timer: Timer, now: number): { title: string; message: string } {
  const late = now - timer.alertDueUtcMs;
  const overdue = late > limits.timer.overdueAfterMs;

  if (timer.mode === "Pomodoro") {
    const next = timer.phase === "Break" ? "Break time" : "Back to work";
    return overdue
      ? { title: "Pomodoro overdue", message: `${next} - ${ago(late)}` }
      : { title: "Pomodoro", message: next };
  }

  if (overdue) {
    const ended = timer.label ? `${timer.label} ended ` : "Ended ";
    return { title: "Timer overdue", message: ended + ago(late) };
  }
  return { title: "Timer", message: timer.label || "Time's up" };
}
