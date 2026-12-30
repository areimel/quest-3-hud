// The deadlines of a link: injectable timers, the silence watchdog, the acks that are due and
// the quiet period before local changes leave.

export interface Timers {
  set(callback: () => void, ms: number): unknown;
  clear(handle: unknown): void;
}

export const systemTimers: Timers = {
  set: (callback, ms) => setTimeout(callback, ms),
  clear: (handle) => clearTimeout(handle as ReturnType<typeof setTimeout>),
};

export interface Countdown {
  /** (Re)starts the count from now. */
  restart(): void;
  stop(): void;
}

export function createCountdown(timers: Timers, ms: number, expired: () => void): Countdown {
  let handle: unknown;
  let running = false;
  const stop = () => {
    if (running) timers.clear(handle);
    running = false;
  };
  return {
    restart() {
      stop();
      running = true;
      handle = timers.set(() => {
        running = false;
        expired();
      }, ms);
    },
    stop,
  };
}

/** One deadline per unacknowledged `sync.docs` message. */
export function createAckTracker(timers: Timers, ms: number, overdue: (seq: number) => void) {
  const waiting = new Map<number, Countdown>();
  return {
    expect(seq: number): void {
      const countdown = createCountdown(timers, ms, () => overdue(seq));
      waiting.set(seq, countdown);
      countdown.restart();
    },
    /** False for a seq that is not waiting. */
    received(seq: number): boolean {
      waiting.get(seq)?.stop();
      return waiting.delete(seq);
    },
    get pending(): number {
      return waiting.size;
    },
    stop(): void {
      for (const countdown of waiting.values()) countdown.stop();
      waiting.clear();
    },
  };
}
