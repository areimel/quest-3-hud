// What the link server needs from the sync engine and the describer, as structural types, so
// that neither is imported here. Also the store pieces it works with.
import type { LinkMessage } from "@quest3hud/schema/link/messages";
import type { DocumentStore, Logger, PictureStore, RejectedDocument } from "../ops/context.ts";

export interface LinkSyncStatus {
  phase: "syncing" | "live";
  lastSyncMs: number | null;
  rejected: RejectedDocument[];
}

export interface LinkSyncSession {
  /** Called right after `welcome` is sent. */
  start(): void;
  /** Every later message, one at a time, in the order of arrival. */
  receive(message: LinkMessage): Promise<void>;
  /** The socket is gone, or a newer link took its place. */
  dispose(): void;
}

export interface LinkSessionDeps<D extends DocumentStore, P extends PictureStore> {
  store: D;
  pictures: P;
  now(): number;
  send(message: LinkMessage): void;
  close(code: number, reason: string): void;
  log: Logger;
  headsetId: string;
  onStatus(status: LinkSyncStatus): void;
  /** The headset sent `unpair`; called before the session closes the link. */
  onUnpair(): Promise<void>;
}

/** The picture store's methods the HTTP routes use besides `PictureStore`'s. */
export interface ScanPictureFiles extends PictureStore {
  info(scanId: string): Promise<{ sha256: string; bytes: number } | null>;
  write(scanId: string, data: Uint8Array): Promise<unknown>;
}

export interface DescriberReply {
  status: number;
  /** Sent as JSON. */
  body: unknown;
}

export interface DescriberHandlers {
  handleModels(): Promise<DescriberReply>;
  handleChatCompletions(body: unknown, signal?: AbortSignal): Promise<DescriberReply>;
}
