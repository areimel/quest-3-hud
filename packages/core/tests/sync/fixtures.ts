import { vi } from "vitest";
import { protocol } from "@quest3hud/schema/contract";
import { encodeLinkMessage, utf8ByteLength } from "@quest3hud/schema/link/messages";
import type { LinkMessage, SyncDocEntry } from "@quest3hud/schema/link/messages";
import type { Revision } from "@quest3hud/schema/link/revisions";
import { createSyncSession } from "../../src/sync/session.ts";
import type { SyncStatus } from "../../src/sync/session.ts";
import { HS, temporaryStores } from "../store/fixtures.ts";

type Of<T extends LinkMessage["type"]> = Extract<LinkMessage, { type: T }>;

export const stores = temporaryStores();

/** A scripted headset on one end of a session; the other end is a real store. */
export async function link() {
  const store = await stores.open();
  const sent: LinkMessage[] = [];
  const closed: { code: number; reason: string }[] = [];
  const statuses: SyncStatus[] = [];
  const logs: string[] = [];
  const log = (message: string) => void logs.push(message);
  const onUnpair = vi.fn();
  const session = createSyncSession({
    store: store.documents,
    pictures: store.pictures,
    now: () => stores.clock.time,
    // Encoding checks every outgoing message against the schema and the size limit.
    send: (message) => {
      const text = encodeLinkMessage(message);
      if (utf8ByteLength(text) > protocol.maxMessageBytes) throw new Error("too large");
      sent.push(JSON.parse(text) as LinkMessage);
    },
    close: (code, reason) => closed.push({ code, reason }),
    log: { info: log, warn: log, error: log },
    headsetId: HS,
    onStatus: (status) => statuses.push(status),
    onUnpair,
  });
  session.start();

  const of = <T extends LinkMessage["type"]>(type: T) =>
    sent.filter((message): message is Of<T> => message.type === type);
  const receive = (message: unknown) => session.receive(message as LinkMessage);
  let seq = 0;

  return {
    store,
    session,
    sent,
    closed,
    statuses,
    logs,
    onUnpair,
    of,
    receive,
    sentDocs: () => of("sync.docs").flatMap((message) => message.docs),
    docs: (docs: SyncDocEntry[]) => receive({ type: "sync.docs", seq: ++seq, docs }),
    /** The headset's half of the connect sequence; it acknowledges what it gets. */
    async connect(manifest: Record<string, Revision> = {}, docs: SyncDocEntry[] = []) {
      await receive({ type: "sync.manifest", docs: manifest });
      if (docs.length) await receive({ type: "sync.docs", seq: ++seq, docs });
      await receive({ type: "sync.done", count: docs.length });
      for (const message of of("sync.docs")) await receive({ type: "sync.ack", seq: message.seq });
    },
    clear: () => void sent.splice(0),
  };
}

export const rev = (t: number): Revision => ({ t, d: HS });

export const listDoc = (id: string, t: number, text = "From the headset"): SyncDocEntry => ({
  id: `notes/${id}`,
  rev: rev(t),
  body: { id, name: id, lines: [{ text, isCheckbox: false, done: false }] },
});
