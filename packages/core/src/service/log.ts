// The host's log file: one JSON line per entry, kept small. Callers give it operation names,
// document ids and counts only; see `Logger`.
import { appendFileSync, renameSync, statSync } from "node:fs";

import type { Logger } from "../ops/context.ts";

/** At this size the file becomes `<name>.1`, replacing the one before. */
export const MAX_LOG_BYTES = 1024 * 1024;
const MAX_FIELD_LENGTH = 2000;

export function createFileLogger(
  file: string,
  now: () => number = Date.now,
  maxBytes: number = MAX_LOG_BYTES,
): Logger {
  const write = (level: "info" | "warn" | "error"): Logger["info"] => (message, fields = {}) => {
    const cut = Object.fromEntries(
      Object.entries(fields).map(([key, value]) => [
        key,
        typeof value === "string" ? value.slice(0, MAX_FIELD_LENGTH) : value,
      ]),
    );
    const line = `${JSON.stringify({ ...cut, time: new Date(now()).toISOString(), level, message })}\n`;
    try {
      const size = statSync(file, { throwIfNoEntry: false })?.size ?? 0;
      if (size && size + Buffer.byteLength(line) > maxBytes) renameSync(file, `${file}.1`);
      appendFileSync(file, line, { mode: 0o600 });
    } catch {
      // A log that cannot be written must not stop the work being logged.
    }
  };
  return { info: write("info"), warn: write("warn"), error: write("error") };
}
