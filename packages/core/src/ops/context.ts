// Everything an operation may touch. All interfaces, so the service wires real parts and tests
// wire fakes (see testing.ts). No Node imports: the renderer may see these types.

export type DocumentKind = "profile" | "notes" | "timer" | "weather" | "prefs" | "scan";

export type DocumentId =
  | `profile/${string}`
  | `notes/${string}`
  | `scan/${string}`
  | "timer"
  | "weather"
  | "prefs";

/** Protocol 6.1: link time of the edit and the device that made it. */
export interface Revision {
  t: number;
  d: string;
}

export interface StoredDocument<B = unknown> {
  id: DocumentId;
  rev: Revision;
  body: B;
}

export type DocumentChange = { id: DocumentId; body: unknown } | { id: DocumentId; deleted: true };

export interface ChangeEvent {
  ids: DocumentId[];
  /** "local" is an edit made here; "remote" arrived from the headset. */
  origin: "local" | "remote";
}

export interface DocumentStore {
  /** A live document, or null when it never existed or is deleted. */
  get<B = unknown>(id: DocumentId): Promise<StoredDocument<B> | null>;
  /** Every live document of a kind, in no promised order. */
  list<B = unknown>(kind: DocumentKind): Promise<StoredDocument<B>[]>;
  /**
   * Writes local edits atomically. Gives each changed document its next revision (protocol 6.2);
   * a body equal to the stored one, or a delete of nothing, gets none. Emits at most one change
   * event, so documents that belong together leave in one message. Returns the changed ids.
   */
  commit(changes: DocumentChange[]): Promise<DocumentId[]>;
  onChange(listener: (event: ChangeEvent) => void): () => void;
}

export interface PictureStore {
  /** Absolute path of a scan's JPEG, or null when the PC does not have it. */
  path(scanId: string): Promise<string | null>;
  read(scanId: string): Promise<Uint8Array | null>;
  remove(scanId: string): Promise<void>;
}

export interface PairedHeadset {
  deviceId: string;
  name: string;
}

export interface PairOffer {
  /** The `q3hud://pair?...` text to draw as a QR code. Holds the pairing secret. */
  uri: string;
  addresses: string[];
  port: number;
  /** The typed-code fallback, as shown: `7K3M-9QXT`. */
  code: string;
  expiresAtMs: number;
}

export interface PairStatus {
  offer: "none" | "open" | "expired" | "locked" | "used";
  expiresAtMs: number | null;
  headset: PairedHeadset | null;
}

export interface RejectedDocument {
  id: DocumentId;
  code: string;
  message: string;
}

export interface LinkStatus {
  connected: boolean;
  headset: PairedHeadset | null;
  port: number;
  lastSyncMs: number | null;
  /** Documents the headset refused to apply (protocol 7.5). */
  rejected: RejectedDocument[];
  /** Why the headset cannot connect, as a sentence ready to show. */
  problem?: string;
}

export interface LinkControl {
  startPairing(): Promise<PairOffer>;
  pairingStatus(): Promise<PairStatus>;
  cancelPairing(): Promise<void>;
  forget(): Promise<void>;
  status(): Promise<LinkStatus>;
  disconnect(): Promise<void>;
  setPort(port: number): Promise<void>;
}

/** PC settings. Never holds secrets. Values are JSON. */
export interface SettingsStore {
  get<T = unknown>(key: string): Promise<T | undefined>;
  set(key: string, value: unknown): Promise<void>;
}

/** Write-only to operations: there is deliberately no way to read a secret back. */
export interface SecretStore {
  /** True when keys come from the environment and cannot be changed here. */
  readonly readOnly?: boolean;
  set(name: string, value: string): Promise<void>;
  has(name: string): Promise<boolean>;
  delete(name: string): Promise<void>;
}

export interface ScanDescription {
  name: string;
  category: string;
  summary: string;
  details: string[];
}

/** Provider calls. The implementation reads keys itself. Throws OpError. */
export interface AiControl {
  testProvider(provider: string): Promise<{ ok: boolean; message: string }>;
  /** A proposal only; saving it is the operation's job. */
  describeScan(scanId: string): Promise<ScanDescription>;
  askScan(scanId: string, question: string): Promise<string>;
}

export interface ChatThread {
  id: string;
  title: string;
  createdMs: number;
  updatedMs: number;
}

export interface ChatMessage {
  id: string;
  role: "user" | "assistant";
  text: string;
  createdMs: number;
  toolCalls?: { toolCallId: string; name: string; ok?: boolean }[];
}

export interface ChatControl {
  threads(): Promise<ChatThread[]>;
  create(title?: string): Promise<ChatThread>;
  get(threadId: string): Promise<{ thread: ChatThread; messages: ChatMessage[] }>;
  /**
   * Resolves with the finished reply; progress goes to `ctx.emit`. Tools run against `ctx`.
   */
  send(ctx: OpContext, threadId: string, text: string): Promise<ChatMessage>;
  confirmTool(threadId: string, toolCallId: string, allow: boolean): Promise<void>;
  stop(threadId: string): Promise<void>;
  delete(threadId: string): Promise<void>;
}

export type ToolStopReason = "refused" | "timedOut" | "changed" | "stopped";

/** Progress of a streaming operation. The final result is the operation's output. */
export type OpEvent =
  | { type: "chat.delta"; threadId: string; text: string }
  | { type: "chat.toolCall"; threadId: string; toolCallId: string; name: string; input: unknown }
  /** A destructive tool waits for `chat.confirmTool`. */
  | {
      type: "chat.confirm";
      threadId: string;
      toolCallId: string;
      name: string;
      input: unknown;
      /** What would be destroyed, resolved by the service: show this, resolve nothing. */
      target: string;
      /** The state the answer is for. */
      fingerprint: string;
    }
  | {
      type: "chat.toolResult";
      threadId: string;
      toolCallId: string;
      ok: boolean;
      result: unknown;
      /** Why a call did not run; absent when it ran, whether or not it worked. */
      reason?: ToolStopReason;
    };

/** Messages and fields must never carry keys, secrets, codes, pictures or request bodies. */
export interface Logger {
  info(message: string, fields?: Record<string, string | number | boolean>): void;
  warn(message: string, fields?: Record<string, string | number | boolean>): void;
  error(message: string, fields?: Record<string, string | number | boolean>): void;
}

export interface OpContext {
  store: DocumentStore;
  pictures: PictureStore;
  link: LinkControl;
  settings: SettingsStore;
  secrets: SecretStore;
  ai: AiControl;
  chat: ChatControl;
  /** `now` is Unix milliseconds; the PC's clock is link time. */
  clock: { now(): number };
  log: Logger;
  deviceId: string;
  paths: { data: string; log: string; socket: string };
  /** For place search. */
  fetch: typeof fetch;
  /** A surface that does not stream passes a function that does nothing. */
  emit(event: OpEvent): void;
  /**
   * The fingerprint a person approved. The operation is then refused unless its `confirm` still
   * gives it, checked under the same lock as the change.
   */
  approved?: string;
}

const queues = new WeakMap<DocumentStore, Promise<unknown>>();

/**
 * Runs read-modify-write sections of one store one at a time. `invoke` does this for every
 * mutating operation that is not `slow`; the sync engine should apply received changes in it.
 * Not re-entrant: never wait inside `work` for something that takes the lock again.
 */
export function withStoreLock<T>(store: DocumentStore, work: () => Promise<T>): Promise<T> {
  const result = (queues.get(store) ?? Promise.resolve()).then(work);
  queues.set(store, result.catch(() => {}));
  return result;
}
