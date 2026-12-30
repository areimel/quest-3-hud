// Queries shared by every screen: one entry per operation and input, one request at a time for
// each, refetched when something it depends on changes. Pure: the fetch function is passed in.
import { OpError } from "@quest3hud/core/ops/errors";

export interface Snapshot {
  data: unknown;
  error: OpError | null;
  fetching: boolean;
}

export const EMPTY: Snapshot = { data: undefined, error: null, fetching: true };

/** A group's queries also depend on the document kinds (and groups) listed here. */
const GROUP_TAGS: Record<string, readonly string[]> = {
  profiles: ["profiles", "profile", "prefs"],   // the active profile is in prefs
  catalog: ["catalog", "scan"],
  pair: ["pair", "link"],
  link: ["link", "pair"],
};

const groupOf = (name: string): string => name.split(".")[0] ?? name;
export const defaultTags = (name: string): readonly string[] => GROUP_TAGS[groupOf(name)] ?? [groupOf(name)];
/** `profile/abc` and `timer` become the tags `profile` and `timer`. */
export const changedTags = (ids: readonly string[]): string[] => [...new Set(ids.map((id) => id.split("/")[0] ?? id))];
export const mutatedTags = (name: string): string[] => [groupOf(name)];

/** The same text for the same input, whatever the order of its keys. */
export function queryKey(name: string, input: unknown): string {
  const sorted = (_: string, x: unknown) =>
    x && typeof x === "object" && !Array.isArray(x)
      ? Object.fromEntries(Object.entries(x).sort(([a], [b]) => (a < b ? -1 : 1)))
      : x;
  return `${name} ${JSON.stringify(input ?? {}, sorted)}`;
}

export interface Query {
  name: string;
  input: unknown;
  tags: readonly string[];
}

interface Entry extends Query {
  snapshot: Snapshot;
  listeners: Set<() => void>;
  running: boolean;
  /** Invalidated while a request was running, whose answer may predate the change. */
  again: boolean;
}

/** `delayMs` gathers a burst of events into one refetch. */
export function createQueryStore(
  fetch: (name: string, input: unknown) => Promise<unknown>,
  { delayMs = 30, maxIdle = 50 } = {},
) {
  const entries = new Map<string, Entry>();
  const dirty = new Set<Entry>();
  let timer: ReturnType<typeof setTimeout> | null = null;

  function update(entry: Entry, patch: Partial<Snapshot>): void {
    entry.snapshot = { ...entry.snapshot, ...patch };
    for (const listener of [...entry.listeners]) listener();
  }

  function load(entry: Entry): void {
    if (entry.running) return;
    entry.running = true;
    if (!entry.snapshot.fetching) update(entry, { fetching: true });
    const done = (patch: Partial<Snapshot>) => {
      entry.running = false;
      const again = entry.again;
      entry.again = false;
      update(entry, { ...patch, fetching: again });
      if (again) load(entry);
    };
    fetch(entry.name, entry.input).then(
      (data) => done({ data, error: null }),
      (error: unknown) => done({
        error: error instanceof OpError ? error : new OpError("unavailable", "The request failed."),
      }),
    );
  }

  function flush(): void {
    timer = null;
    for (const entry of dirty) {
      if (entry.running) entry.again = true;
      else load(entry);
    }
    dirty.clear();
  }

  function mark(match: (entry: Entry) => boolean): void {
    for (const entry of entries.values()) {
      if (!match(entry)) continue;
      if (entry.listeners.size) dirty.add(entry);
      // Unwatched ones are read again on return, but a request already running would stand for that.
      else if (entry.running) entry.again = true;
    }
    if (dirty.size) timer ??= setTimeout(flush, delayMs);
  }

  /** Keeps unwatched answers for a quick return, but not without limit. */
  function trim(): void {
    for (const [key, entry] of entries) {
      if (entries.size <= maxIdle) return;
      if (!entry.listeners.size) entries.delete(key);
    }
  }

  return {
    read: (key: string): Snapshot => entries.get(key)?.snapshot ?? EMPTY,
    subscribe(key: string, query: Query, listener: () => void): () => void {
      let entry = entries.get(key);
      if (!entry) {
        entry = { ...query, snapshot: EMPTY, listeners: new Set(), running: false, again: false };
        entries.set(key, entry);
      }
      entry.tags = [...new Set([...(entry.listeners.size ? entry.tags : []), ...query.tags])];
      entry.listeners.add(listener);
      load(entry);
      return () => {
        entry.listeners.delete(listener);
        trim();
      };
    },
    refresh(key: string): void {
      const entry = entries.get(key);
      if (entry) load(entry);
    },
    invalidate(tags: readonly string[]): void {
      mark((entry) => entry.tags.some((tag) => tags.includes(tag)));
    },
    invalidateAll: (): void => mark(() => true),
  };
}
