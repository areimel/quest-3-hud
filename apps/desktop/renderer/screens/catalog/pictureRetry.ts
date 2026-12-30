// Pictures arrive from the headset after their scan and nothing announces it: look again a few
// times, further apart, then stop until something changes.
const DELAYS_MS = [2_000, 5_000, 15_000, 30_000, 60_000] as const;

/** How long to wait before retry number `attempt` (from 0); null when there are no more. */
export const retryDelay = (attempt: number): number | null => DELAYS_MS[attempt] ?? null;
