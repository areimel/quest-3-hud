// How a failure is printed and which exit code it gets.
import { OpError } from "@quest3hud/core/ops/errors";
import type { OpErrorCode, OpErrorShape } from "@quest3hud/core/ops/errors";

import type { Io } from "./io.ts";

/** 0 is success and 1 a fault in `hud` itself. */
export const EXIT_CODES: Readonly<Record<OpErrorCode, number>> = {
  invalid: 2, // the command line or the input is wrong
  not_found: 3,
  refused: 4, // against the rules, or a destructive action that was not confirmed
  conflict: 5,
  unavailable: 6, // no service, provider, headset or key
  unauthorized: 7,
};

export const INTERRUPTED = 130;

export function shapeOf(error: unknown): OpErrorShape {
  if (error instanceof OpError) return error.toShape();
  return { code: "unavailable", message: error instanceof Error ? error.message : String(error) };
}

/** Prints the error and returns the exit code. With `json`, it is the only thing on stdout. */
export function reportError(io: Io, error: unknown, json: boolean): number {
  const { code, message } = shapeOf(error);
  if (json) io.write(`${JSON.stringify({ error: { code, message } })}\n`);
  else io.writeError(`error (${code}): ${message}\n`);
  return error instanceof OpError ? EXIT_CODES[code] : 1;
}
