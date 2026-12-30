export const opErrorCodes = [
  "not_found", // no such profile, list, line, scan, thread or operation
  "invalid", // the input does not fit the operation
  "refused", // the edit is against the rules; the message is the reason, ready to show
  "conflict", // the current state does not allow it, e.g. a profile id that differs only in case
  "unavailable", // something needed is missing or failed: provider, key, headset, server
  "unauthorized", // a key or credential was rejected
] as const;

export type OpErrorCode = (typeof opErrorCodes)[number];

/** How an OpError crosses IPC, the service socket and `--json` output. */
export interface OpErrorShape {
  code: OpErrorCode;
  message: string;
}

export class OpError extends Error {
  readonly code: OpErrorCode;

  constructor(code: OpErrorCode, message: string) {
    super(message);
    this.name = "OpError";
    this.code = code;
  }

  toShape(): OpErrorShape {
    return { code: this.code, message: this.message };
  }

  static from(shape: OpErrorShape): OpError {
    return new OpError(shape.code, shape.message);
  }
}
