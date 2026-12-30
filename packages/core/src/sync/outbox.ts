// What the PC sends as `sync.docs`: numbering, size rules, acks, and the documents the headset
// refused (protocol 7.3 to 7.5).
import { protocol } from "@quest3hud/schema/contract";
import type { RejectCode } from "@quest3hud/schema/contract";
import { compareSendOrder } from "@quest3hud/schema/ids";
import { utf8ByteLength } from "@quest3hud/schema/link/messages";
import type { LinkMessage, SyncRejectMessage } from "@quest3hud/schema/link/messages";
import { compareRevisions } from "@quest3hud/schema/link/revisions";
import type { Revision } from "@quest3hud/schema/link/revisions";
import type { DocumentId, Logger, RejectedDocument } from "../ops/context.ts";
import type { WireDocument } from "../store/documentSync.ts";
import { toBatches } from "./batching.ts";
import { createAckTracker } from "./timers.ts";
import type { Timers } from "./timers.ts";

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
  let seq = 0;

  function refuse(id: string, rev: Revision, code: RejectCode, message: string): void {
    rejected.set(id, { id: id as DocumentId, rev, code, message });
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
      for (const docs of toBatches(groups.map((group) => group.filter(sendable)))) {
        seq += 1;
        acks.expect(seq);
        docs.sort(compareSendOrder);
        deps.send({ type: "sync.docs", seq, docs: docs as Extract<LinkMessage, { type: "sync.docs" }>["docs"] });
        count += docs.length;
      }
      return count;
    },
    ack: (acked: number): boolean => acks.received(acked),
    reject(message: SyncRejectMessage): void {
      for (const doc of message.docs) refuse(doc.id, doc.rev, doc.code, doc.message);
      deps.rejectedChanged();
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
