import { useEffect } from "react";
import { useLatest } from "../../hooks/useLatest";
import { retryDelay } from "./pictureRetry";

/** Calls `refresh` on the retry schedule while pictures are missing; starts over when which ones changes. */
export function useMissingPictures(missing: string, refresh: () => void): void {
  const latest = useLatest(refresh);
  useEffect(() => {
    if (!missing) return;
    let timer: ReturnType<typeof setTimeout>;
    const wait = (attempt: number) => {
      const delay = retryDelay(attempt);
      if (delay === null) return;
      timer = setTimeout(() => { latest.current(); wait(attempt + 1); }, delay);
    };
    wait(0);
    return () => clearTimeout(timer);
  }, [missing, latest]);
}
