// Why a provider call did not work. The provider's own words are never passed on: they can quote a
// key or the request, so every message here is ours and short enough for the headset.
import { APICallError, NoObjectGeneratedError, RetryError } from "ai";

import { OpError } from "../ops/errors.ts";

export type AiFailure = "not-configured" | "key-refused" | "timeout" | "failed";

const codes = {
  "not-configured": "unavailable",
  "key-refused": "unauthorized",
  timeout: "unavailable",
  failed: "unavailable",
} as const;

export class AiError extends OpError {
  readonly failure: AiFailure;
  /** The provider's HTTP status, when it answered with one. */
  readonly status: number | undefined;

  constructor(failure: AiFailure, message: string, status?: number) {
    super(codes[failure], message);
    this.failure = failure;
    this.status = status;
  }
}

/** Turns anything a provider call threw into an OpError that is safe to show and to log. */
export function providerError(error: unknown, signal?: AbortSignal): OpError {
  if (error instanceof OpError) return error;
  const reason = signal?.aborted ? (signal.reason as { name?: unknown } | undefined) : undefined;
  if (reason?.name === "TimeoutError" || (error as Error | null)?.name === "TimeoutError") {
    return new AiError("timeout", "The AI provider did not answer in time.");
  }
  if (signal?.aborted) return new AiError("failed", "The request was stopped.");

  const cause: unknown = RetryError.isInstance(error) ? error.lastError : error;
  if (NoObjectGeneratedError.isInstance(cause)) {
    return new AiError("failed", "The model did not return a usable description.");
  }
  if (!APICallError.isInstance(cause)) {
    return new AiError("failed", "The AI provider could not be reached or failed.");
  }
  const status = cause.statusCode;
  if (status === 401 || status === 403) {
    return new AiError("key-refused", "The AI provider refused the key set on the PC.", status);
  }
  if (status === 404) {
    return new AiError("failed", "The AI provider does not have that model or address.", status);
  }
  if (status === 429) {
    return new AiError("failed", "The AI provider is limiting requests. Try again soon.", status);
  }
  if (status === undefined) return new AiError("failed", "The AI provider could not be reached.");
  return new AiError("failed", `The AI provider failed with status ${status}.`, status);
}

/** Log fields for a failure: its kind and status, nothing the provider said. */
export function failureFields(error: OpError): Record<string, string | number> {
  if (!(error instanceof AiError)) return { code: error.code };
  return { failure: error.failure, ...(error.status ? { status: error.status } : {}) };
}
