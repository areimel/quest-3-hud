// What the PC sends as `sync.docs`: numbering, size rules, acks, and the documents the headset
// refused (protocol 7.3 to 7.5).
import { protocol } from "@quest3hud/schema/contract";
import type { RejectCode } from "@quest3hud/schema/contract";
import { compareSendOrder } from "@quest3hud/schema/ids";
import { foldCase } from "@quest3hud/schema/text";
import { utf8ByteLength } from "@quest3hud/schema/link/messages";
import type { LinkMessage, SyncRejectMessage } from "@quest3hud/schema/link/messages";
import { compareRevisions } from "@quest3hud/schema/link/revisions";
import type { Revision } from "@quest3hud/schema/link/revisions";
import type { DocumentId, Logger, RejectedDocument } from "../ops/context.ts";
import type { WireDocument } from "../store/documentSync.ts";
import { toBatches } from "./batching.ts";
import { createAckTracker } from "./timers.ts";
import type { Timers } from "./timers.ts";

/** How many refused documents are remembered; the oldest go first. */
export const MAX_REJECTED = 100;

/** Splits a batch so that no message repeats an id ignoring case (the receiver refuses that). */
function withoutRepeats(docs: readonly WireDocument[]): WireDocument[][] {
  const parts: { ids: Set<string>; docs: WireDocument[] }[] = [];
  for (const doc of docs) {
    const id = foldCase(doc.id);
    let part = parts.find((one) => !one.ids.has(id));
    if (!part) parts.push((part = { ids: new Set(), docs: [] }));
    part.ids.add(id);
    part.docs.push(doc);
  }
  return parts.map((part) => part.docs);
}

export interface OutboxDeps {
  send(message: LinkMessage): void;
  log: Logger;
  timers: Timers;
  ackOverdue(seq: number): void;
  rejectedChanged(): void;
}

export function createOutbox(deps: OutboxDeps) {
  const acks = createAckTracker(deps.timers, protocol.ackTimeoutMs, deps.ackOverdue);
  const rejected = new Map<string, RejectedDocument & { rev: Revision }>();
  /** The latest revision sent per id, until its message is acknowledged. Only these can be refused. */
  const unacked = new Map<string, { rev: Revision; seq: number }>();
  let seq = 0;

  function refuse(id: string, rev: Revision, code: RejectCode, message: string): void {
    rejected.delete(id); // so that the entry counts as the newest
    rejected.set(id, { id: id as DocumentId, rev, code, message });
    if (rejected.size > MAX_REJECTED) rejected.delete(rejected.keys().next().value!);
    deps.log.warn("Document not synced.", { id, code });
  }

  /** False for a document that must not go: refused at this revision, or too large. */
  function sendable(doc: WireDocument): boolean {
    const refused = rejected.get(doc.id);
    if (refused && compareRevisions(refused.rev, doc.rev) === 0) return false;
    if (doc.deleted !== true && utf8ByteLength(JSON.stringify(doc.body)) > protocol.maxDocumentBytes) {
      refuse(doc.id, doc.rev, "too-large", "body: too large to send");
      deps.rejectedChanged();
      return false;
    }
    // A newer revision supersedes what was refused.
    if (rejected.delete(doc.id)) deps.rejectedChanged();
    return true;
  }

  return {
    /** Sends the groups, each within one message where the limits allow. Returns how many documents went. */
    send(groups: readonly (readonly WireDocument[])[]): number {
      let count = 0;
      const batches = toBatches(groups.map((group) => group.filter(sendable)));
      for (const docs of batches.flatMap(withoutRepeats)) {
        seq += 1;
        acks.expect(seq);
        for (const { id, rev } of docs) unacked.set(id, { rev, seq });
        docs.sort(compareSendOrder);
        deps.send({ type: "sync.docs", seq, docs: docs as Extract<LinkMessage, { type: "sync.docs" }>["docs"] });
        count += docs.length;
      }
      return count;
    },
    ack(acked: number): boolean {
      // A rejection comes before the ack of its message (7.4), so none is due after it.
      for (const [id, last] of unacked) if (last.seq === acked) unacked.delete(id);
      return acks.received(acked);
    },
    /** Ignores what was not sent at that revision, or was superseded by a later send. */
    reject(message: SyncRejectMessage): void {
      const known = message.docs.filter((doc) => {
        const last = unacked.get(doc.id);
        return last !== undefined && compareRevisions(last.rev, doc.rev) === 0;
      });
      for (const doc of known) refuse(doc.id, doc.rev, doc.code, doc.message);
      if (known.length) deps.rejectedChanged();
    },
    /** The peer's newer version of this document was applied: nothing about ours holds any more. */
    applied(id: string): void {
      unacked.delete(id);
      if (rejected.delete(id)) deps.rejectedChanged();
    },
    get rejected(): RejectedDocument[] {
      return [...rejected.values()].map(({ id, code, message }) => ({ id, code, message }));
    },
    get pendingAcks(): number {
      return acks.pending;
    },
    stop: () => acks.stop(),
  };
}
