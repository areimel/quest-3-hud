// Splitting documents into `sync.docs` messages within the protocol's limits (7.3).
import { protocol } from "@quest3hud/schema/contract";
import { utf8ByteLength } from "@quest3hud/schema/link/messages";

// Room for `{"type":"sync.docs","seq":...,"docs":[]}` around the entries.
const ENVELOPE_BYTES = 128;

export interface BatchLimits {
  maxDocuments: number;
  /** What a message aims at; a group that belongs together may go over it. */
  targetBytes: number;
  /** What no message may exceed. */
  maxBytes: number;
}

const PROTOCOL_LIMITS: BatchLimits = {
  maxDocuments: protocol.maxDocumentsPerMessage,
  targetBytes: protocol.batchTargetBytes,
  maxBytes: protocol.maxMessageBytes,
};

/** Bytes of one entry in a message, its comma included. */
export const entryBytes = (entry: unknown): number => utf8ByteLength(JSON.stringify(entry)) + 1;

/**
 * Fills messages in order. Each group stays in one message, unless it alone is over the
 * document count or the hard size limit.
 */
export function toBatches<T>(
  groups: readonly (readonly T[])[],
  limits: BatchLimits = PROTOCOL_LIMITS,
): T[][] {
  const batches: T[][] = [];
  let batch: T[] = [];
  let bytes = ENVELOPE_BYTES;

  const close = () => {
    if (batch.length) batches.push(batch);
    batch = [];
    bytes = ENVELOPE_BYTES;
  };
  const fits = (count: number, size: number) =>
    batch.length + count <= limits.maxDocuments && bytes + size <= limits.targetBytes;
  const add = (entries: readonly T[], size: number) => {
    if (batch.length && !fits(entries.length, size)) close();
    batch.push(...entries);
    bytes += size;
  };

  for (const group of groups) {
    const sizes = group.map(entryBytes);
    const size = sizes.reduce((sum, one) => sum + one, 0);
    const whole = group.length <= limits.maxDocuments && ENVELOPE_BYTES + size <= limits.maxBytes;
    if (whole) add(group, size);
    else group.forEach((entry, i) => add([entry], sizes[i]!));
  }
  close();
  return batches;
}
