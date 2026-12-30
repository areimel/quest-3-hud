import { useEffect, useState } from "react";
import type { Timer } from "@quest3hud/schema/documents/timer";
import { liveTimer, nextTickMs, timerControls } from "./timerModel";

/** Recomputes from the wall clock about once a second; no tick is ever counted. */
export function useLiveTimer(timer: Timer) {
  const [tick, setTick] = useState(0);
  useEffect(() => {
    const id = setTimeout(() => setTick((n) => n + 1), nextTickMs(timer, Date.now()) + 5);
    return () => clearTimeout(id);
  }, [timer, tick]);
  const now = Date.now();
  return { ...liveTimer(timer, now), controls: timerControls(timer, now) };
}
