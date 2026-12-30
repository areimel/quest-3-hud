import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { OpError } from "@quest3hud/core/ops/errors";
import { changedTags, createQueryStore, defaultTags, mutatedTags, queryKey } from "../../renderer/data/queryStore";

beforeEach(() => vi.useFakeTimers());
afterEach(() => vi.useRealTimers());

/** A store whose requests are answered by hand, in order. */
function setup() {
  const pending: { resolve(v: unknown): void; reject(e: unknown): void }[] = [];
  const fetch = vi.fn(() => new Promise<unknown>((resolve, reject) => pending.push({ resolve, reject })));
  const store = createQueryStore(fetch);
  const answer = async (value: unknown) => { pending.shift()?.resolve(value); await vi.advanceTimersByTimeAsync(0); };
  const fail = async (error: unknown) => { pending.shift()?.reject(error); await vi.advanceTimersByTimeAsync(0); };
  const watch = (name: string, input: unknown = {}) => {
    const key = queryKey(name, input);
    const stop = store.subscribe(key, { name, input, tags: defaultTags(name) }, () => {});
    return { key, stop, read: () => store.read(key) };
  };
  return { store, fetch, answer, fail, watch };
}

describe("tags", () => {
  it("maps events to the groups that depend on them", () => {
    expect(defaultTags("catalog.list")).toContain(changedTags(["scan/a", "scan/b"])[0]);
    expect(defaultTags("profiles.get")).toEqual(expect.arrayContaining(changedTags(["profile/a", "prefs"])));
    expect(defaultTags("link.status")).toContain(mutatedTags("pair.forget")[0]);
    expect(defaultTags("notes.lists")).toEqual(["notes"]);
  });
  it("keys an input the same whatever the order of its keys", () => {
    expect(queryKey("a.b", { x: 1, y: [{ b: 2, a: 1 }] })).toBe(queryKey("a.b", { y: [{ a: 1, b: 2 }], x: 1 }));
    expect(queryKey("a.b", undefined)).toBe(queryKey("a.b", {}));
  });
});

describe("createQueryStore", () => {
  it("shares one request between identical queries", async () => {
    const { fetch, answer, watch } = setup();
    const a = watch("notes.lists");
    const b = watch("notes.lists");
    expect(fetch).toHaveBeenCalledTimes(1);
    await answer(1);
    expect(a.read()).toBe(b.read());
    expect(a.read()).toEqual({ data: 1, error: null, fetching: false });
  });

  it("gathers a burst of changes into one refetch and keeps the data meanwhile", async () => {
    const { store, fetch, answer, watch } = setup();
    const q = watch("notes.lists");
    watch("timer.get");
    await answer(1);
    await answer(2);
    for (let i = 0; i < 5; i++) store.invalidate(["notes"]);
    await vi.advanceTimersByTimeAsync(50);
    expect(fetch).toHaveBeenCalledTimes(3);
    expect(q.read()).toMatchObject({ data: 1, fetching: true });
  });

  it("asks again when a change arrives during a request", async () => {
    const { store, fetch, answer, watch } = setup();
    const q = watch("notes.lists");
    store.invalidate(["notes"]);
    await vi.advanceTimersByTimeAsync(50);
    expect(fetch).toHaveBeenCalledTimes(1);
    await answer("old");
    expect(fetch).toHaveBeenCalledTimes(2);
    await answer("new");
    expect(q.read()).toMatchObject({ data: "new", fetching: false });
  });

  it("keeps the last data through a failure and clears the error on success", async () => {
    const { store, answer, fail, watch } = setup();
    const q = watch("notes.lists");
    await answer(1);
    store.refresh(q.key);
    await fail(new OpError("refused", "No."));
    expect(q.read()).toMatchObject({ data: 1, error: { code: "refused", message: "No." } });
    store.refresh(q.key);
    await answer(2);
    expect(q.read()).toMatchObject({ data: 2, error: null });
  });

  it("leaves unwatched queries alone and refetches them on return", async () => {
    const { store, fetch, answer, watch } = setup();
    watch("notes.lists").stop();
    await answer(1);
    store.invalidateAll();
    await vi.advanceTimersByTimeAsync(50);
    expect(fetch).toHaveBeenCalledTimes(1);
    expect(watch("notes.lists").read()).toMatchObject({ data: 1, fetching: true });
    expect(fetch).toHaveBeenCalledTimes(2);
  });

  it("asks again when a change arrives while nothing watches a running request", async () => {
    const { store, fetch, answer, watch } = setup();
    watch("notes.lists").stop();
    store.invalidate(["notes"]);
    await vi.advanceTimersByTimeAsync(50);
    const back = watch("notes.lists");
    await answer("old");
    expect(fetch).toHaveBeenCalledTimes(2);
    await answer("new");
    expect(back.read()).toMatchObject({ data: "new", fetching: false });
  });
});
