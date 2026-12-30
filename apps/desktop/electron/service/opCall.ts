// One `ops:invoke` from the page, which is untrusted: the name must be an operation the desktop
// offers and the input small. The service checks the input itself against the operation.
import type { OpEvent } from "@quest3hud/core/ops/context";
import { OpError } from "@quest3hud/core/ops/errors";
import type { OpReply } from "../../shared/ipc/ops";
import type { Service } from "./serviceCore";

/** Serialised size. Well above the largest document, well below the socket's 4 MiB frame. */
export const MAX_INPUT_BYTES = 1024 * 1024;
/** Take a file path, so only main calls them, with a path from its own dialog (`catalog:export`). */
const MAIN_ONLY: ReadonlySet<unknown> = new Set(["catalog.export"]);
const CALL_ID = /^[A-Za-z0-9-]{1,64}$/;

/** The input as plain JSON, so nothing else crosses to the service. */
export function plainInput(input: unknown): unknown {
  let text: string | undefined;
  try { text = JSON.stringify(input ?? {}); } catch { text = undefined; }
  if (text === undefined) throw new OpError("invalid", "The input is not plain data.");
  if (Buffer.byteLength(text) > MAX_INPUT_BYTES) throw new OpError("invalid", "That is too much to send at once.");
  return JSON.parse(text) as unknown;
}

export async function runOpCall(
  service: Pick<Service, "client" | "operations">,
  [name, input, callId]: readonly unknown[],
  onEvent: (callId: string, event: OpEvent) => void,
): Promise<OpReply> {
  try {
    if (typeof callId !== "string" || !CALL_ID.test(callId)) throw new OpError("invalid", "Bad call id.");
    const known = typeof name === "string" && !MAIN_ONLY.has(name) && (await service.operations()).some((op) => op.name === name);
    if (!known) throw new OpError("not_found", "There is no such operation.");
    const plain = plainInput(input);
    const client = await service.client();
    const result = await client.invoke(name as string, plain, { onEvent: (event) => onEvent(callId, event) });
    return { ok: true, output: result.output };
  } catch (error) {
    const known = error instanceof OpError ? error : new OpError("unavailable", "The operation failed. See the log.");
    return { ok: false, error: known.toShape() };
  }
}
