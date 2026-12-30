// What to do when the page's process dies. No electron import, so tests can run it.
export type RecoveryAction = "ignore" | "reload" | "recreate" | "give-up";

const WINDOW_MS = 60_000;
const MAX_RELOADS = 3;

/**
 * At most three reloads within a minute, then one new window; a crash within a minute of that gives up.
 * One instance for the app's life, so the count survives the window being recreated.
 */
export function createRendererRecovery() {
  let reloads: number[] = [];
  let recreatedAt: number | null = null;
  const reset = (): void => { reloads = []; recreatedAt = null; };
  return {
    reset,
    next(reason: string, now: number): RecoveryAction {
      if (reason === "clean-exit") return "ignore";
      if (recreatedAt !== null) {
        if (now - recreatedAt < WINDOW_MS) return "give-up";
        recreatedAt = null;
      }
      reloads = reloads.filter((t) => now - t < WINDOW_MS);
      if (reloads.length < MAX_RELOADS) { reloads.push(now); return "reload"; }
      reloads = [];
      recreatedAt = now;
      return "recreate";
    },
  };
}
