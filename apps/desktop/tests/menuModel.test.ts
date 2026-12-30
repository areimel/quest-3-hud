import { describe, expect, it } from "vitest";
import { DEV_ACTIONS, buildMenuModel, type MenuEntry } from "../shared/menuModel";

const screens = [{ id: "headset", label: "Headset" }, { id: "notes", label: "Notes" }];
const model = (o: { mac?: boolean; dev?: boolean } = {}) => buildMenuModel({ mac: !!o.mac, dev: !!o.dev, screens });
const entries = (o: { mac?: boolean; dev?: boolean } = {}): MenuEntry[] => model(o).flatMap((g) => g.entries);
const accelerators = (mac: boolean): string[] => entries({ mac, dev: true }).flatMap((e) =>
  e.kind === "command" ? e.command.accelerator ?? [] : e.kind === "action" ? e.accelerator ?? [] : []);

describe("buildMenuModel", () => {
  it("lists a Go entry per screen", () => {
    const go = model().find((g) => g.id === "go")!.entries;
    expect(go.map((e) => e.kind === "command" && e.command.id)).toEqual(["go.headset", "go.notes"]);
  });
  it("shows developer actions only in dev", () => {
    const actions = (dev: boolean) => entries({ dev }).flatMap((e) => (e.kind === "action" ? [e.action] : []));
    for (const a of DEV_ACTIONS) {
      expect(actions(true)).toContain(a);
      expect(actions(false)).not.toContain(a);
    }
  });
  it("registers no accelerator twice", () => {
    for (const mac of [false, true]) {
      const all = accelerators(mac);
      expect(new Set(all).size, `mac=${mac}`).toBe(all.length);
    }
  });
  it("adds the app group on Mac only", () => {
    expect(model({ mac: true })[0].id).toBe("app");
    expect(model()[0].id).toBe("file");
  });
});
