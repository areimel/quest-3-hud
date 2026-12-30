// An in-memory OpContext for tests. Real enough for operations: revisions, tombstones and change
// events behave as the store's do. Parts an operation test does not need refuse with
// "unavailable"; pass your own through `overrides`.
import type {
  ChangeEvent,
  DocumentChange,
  DocumentId,
  DocumentStore,
  OpContext,
  OpEvent,
  Revision,
  StoredDocument,
} from "./context.ts";
import { OpError } from "./errors.ts";

export function createMemoryStore(
  now: () => number,
  deviceId: string,
  seed: Partial<Record<DocumentId, unknown>> = {},
): DocumentStore {
  // A tombstone is an entry without a body; it keeps the revision.
  const entries = new Map<DocumentId, { rev: Revision; body?: unknown }>(
    Object.entries(seed).map(([id, body]) => [id as DocumentId, { rev: { t: 0, d: "" }, body }]),
  );
  const listeners = new Set<(event: ChangeEvent) => void>();

  const read = <B>(id: DocumentId): StoredDocument<B> | null => {
    const entry = entries.get(id);
    if (!entry || entry.body === undefined) return null;
    return { id, rev: entry.rev, body: structuredClone(entry.body) as B };
  };

  const apply = (change: DocumentChange): boolean => {
    const previous = entries.get(change.id);
    const body = "deleted" in change ? undefined : structuredClone(change.body);
    // Good enough for tests: the same properties in another order count as a change.
    if (JSON.stringify(previous?.body) === JSON.stringify(body)) return false;
    const t = previous ? Math.max(now(), previous.rev.t + 1) : now();
    entries.set(change.id, { rev: { t, d: deviceId }, body });
    return true;
  };

  return {
    get: async <B>(id: DocumentId) => read<B>(id),
    list: async <B>(kind: string) =>
      [...entries.keys()]
        .filter((id) => id === kind || id.startsWith(`${kind}/`))
        .flatMap((id) => read<B>(id) ?? []),
    async commit(changes) {
      const ids = changes.filter(apply).map((change) => change.id);
      if (ids.length) for (const listener of listeners) listener({ ids, origin: "local" });
      return ids;
    },
    onChange(listener) {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
  };
}

async function missing(): Promise<never> {
  throw new OpError("unavailable", "Not provided by the test context.");
}

export interface TestContext extends OpContext {
  /** Advance or set this to move the clock. */
  time: number;
  events: OpEvent[];
  changes: ChangeEvent[];
  logs: string[];
}

export function createTestContext(
  options: {
    documents?: Partial<Record<DocumentId, unknown>>;
    pictures?: Record<string, Uint8Array>;
    overrides?: Partial<OpContext>;
  } = {},
): TestContext {
  const deviceId = "pc_0000000000000001";
  const settings = new Map<string, unknown>();
  const secrets = new Map<string, string>();
  const pictures = new Map(Object.entries(options.pictures ?? {}));
  const events: OpEvent[] = [];
  const changes: ChangeEvent[] = [];
  const logs: string[] = [];
  const record = (message: string, fields?: object) => {
    logs.push(fields ? `${message} ${JSON.stringify(fields)}` : message);
  };
  const clock = { now: () => ctx.time };

  const ctx: TestContext = {
    time: 1_798_675_200_000,
    events,
    changes,
    logs,
    store: createMemoryStore(() => clock.now(), deviceId, options.documents),
    pictures: {
      path: async (id) => (pictures.has(id) ? `/test/pictures/${id}.jpg` : null),
      read: async (id) => pictures.get(id) ?? null,
      remove: async (id) => void pictures.delete(id),
    },
    link: {
      startPairing: missing,
      pairingStatus: missing,
      cancelPairing: missing,
      forget: missing,
      status: missing,
      disconnect: missing,
      setPort: missing,
    },
    settings: {
      get: async <T>(key: string) => settings.get(key) as T | undefined,
      set: async (key, value) => void settings.set(key, value),
    },
    secrets: {
      set: async (name, value) => void secrets.set(name, value),
      has: async (name) => secrets.has(name),
      delete: async (name) => void secrets.delete(name),
    },
    ai: { testProvider: missing, describeScan: missing, askScan: missing },
    chat: {
      threads: missing,
      create: missing,
      get: missing,
      send: missing,
      confirmTool: missing,
      stop: missing,
      delete: missing,
    },
    clock,
    log: { info: record, warn: record, error: record },
    deviceId,
    paths: { data: "/test/data", log: "/test/log", socket: "/test/hud.sock" },
    fetch: missing,
    emit: (event) => void events.push(event),
    ...options.overrides,
  };
  ctx.store.onChange((event) => changes.push(event));
  return ctx;
}
