import type { ServiceClient } from "@quest3hud/core/service/client";
import { describe, expect, it } from "vitest";
import { startAppearanceBridge } from "../../electron/appearanceBridge";
import type { ModeSetting } from "../../shared/settings";

const settle = () => new Promise((r) => setTimeout(r, 0));

function fakeClient(appearance: ModeSetting) {
  const mutations = new Set<(name: string) => void>();
  const closes: (() => void)[] = [];
  const store = { appearance, writes: [] as ModeSetting[] };
  const mutate = (name: string) => { for (const cb of mutations) cb(name); };
  const client = {
    async invoke(name: string, input?: { appearance: ModeSetting }) {
      if (name === "settings.set") { store.appearance = input!.appearance; store.writes.push(input!.appearance); mutate(name); }
      return { output: { appearance: store.appearance } };
    },
    onMutation: (cb: (name: string) => void) => { mutations.add(cb); return () => mutations.delete(cb); },
    onClose: (cb: () => void) => { closes.push(cb); return () => {}; },
  } as unknown as ServiceClient;
  /** Another program (CLI, assistant) changes it. */
  const external = (next: ModeSetting) => { store.appearance = next; mutate("settings.set"); };
  return { client, store, external, mutate, close: () => closes.forEach((cb) => cb()) };
}

function fakeApp(mode: ModeSetting) {
  const listeners: ((m: ModeSetting) => void)[] = [];
  const app = {
    mode,
    applied: [] as ModeSetting[],
    getMode: () => app.mode,
    setMode: (m: ModeSetting) => { app.applied.push(m); app.change(m); },
    change: (m: ModeSetting) => { app.mode = m; listeners.forEach((cb) => cb(m)); },
    onModeChanged: (cb: (m: ModeSetting) => void) => { listeners.push(cb); },
  };
  return app;
}

function start(app: ReturnType<typeof fakeApp>, client: () => Promise<ServiceClient>) {
  const warnings: string[] = [];
  startAppearanceBridge({ ...app, getMode: app.getMode, service: { client }, warn: (m) => warnings.push(m) });
  return warnings;
}

describe("startAppearanceBridge", () => {
  it("pushes the app's mode when the service starts", async () => {
    const app = fakeApp("dark");
    const s = fakeClient("system");
    start(app, async () => s.client);
    await settle();
    expect(s.store.writes).toEqual(["dark"]);
    expect(app.applied).toEqual([]);
  });

  it("keeps the user's newer choice over a change read at the same moment", async () => {
    const app = fakeApp("dark");
    const s = fakeClient("dark");
    start(app, async () => s.client);
    await settle();
    s.external("system");
    app.change("light");
    await settle();
    expect(app.mode).toBe("light");
    expect(s.store.appearance).toBe("light");
  });

  it("applies another program's change once, without writing it back", async () => {
    const app = fakeApp("dark");
    const s = fakeClient("dark");
    start(app, async () => s.client);
    await settle();
    s.external("light");
    await settle();
    expect(app.applied).toEqual(["light"]);
    expect(s.store.writes).toEqual(["dark"]);   // the push at start, nothing after
  });

  it("writes the user's change and does not echo it back", async () => {
    const app = fakeApp("dark");
    const s = fakeClient("dark");
    start(app, async () => s.client);
    await settle();
    app.change("light");
    app.change("system");
    await settle();
    expect(s.store.appearance).toBe("system");
    expect(app.mode).toBe("system");
    expect(app.applied).toEqual([]);
  });

  it("ignores a settings change that left the appearance alone", async () => {
    const app = fakeApp("dark");
    const s = fakeClient("dark");
    start(app, async () => s.client);
    await settle();
    s.mutate("settings.set");
    s.mutate("notes.addLine");
    await settle();
    expect(app.applied).toEqual([]);
  });

  it("lets the app win again on the client that replaces a closed one", async () => {
    const app = fakeApp("dark");
    const first = fakeClient("dark");
    const second = fakeClient("light");
    let current = first;
    start(app, async () => current.client);
    await settle();
    current = second;
    first.close();
    await settle();
    expect(second.store.writes).toEqual(["dark"]);
    second.external("system");
    await settle();
    expect(app.mode).toBe("system");
  });

  it("waits out an unavailable service and attaches at the next change", async () => {
    const app = fakeApp("dark");
    const s = fakeClient("system");
    let up = false;
    const warnings = start(app, () => (up ? Promise.resolve(s.client) : Promise.reject(new Error("down"))));
    await settle();
    app.change("light");
    await settle();
    up = true;
    app.change("dark");
    await settle();
    expect(s.store.appearance).toBe("dark");
    expect(warnings).toEqual([]);
  });
});
