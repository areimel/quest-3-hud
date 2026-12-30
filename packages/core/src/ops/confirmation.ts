// What a destructive operation is about to destroy, for a person to approve, and the proof that
// it is still the same when the approval is used.
import { createHash } from "node:crypto";
import { OpError } from "./errors.ts";

export interface Confirmation<I = Record<string, unknown>> {
  /** What would be destroyed, in plain words, to show to a person. */
  target: string;
  /** Changes when the canonical ids or the content that would be destroyed change. */
  fingerprint: string;
  /** The input with every "id or name" resolved to the id, so that approval cannot move. */
  input: I;
}

/** `state` is plain JSON: the resolved ids and the content the operation would destroy. */
export function confirmation<I>(target: string, input: I, state: unknown): Confirmation<I> {
  const fingerprint = createHash("sha256").update(JSON.stringify(state)).digest("hex");
  return { target, input, fingerprint };
}

export class StateChangedError extends OpError {
  constructor() {
    super("conflict", "That changed while you were deciding, so nothing was done.");
  }
}
