import { describe, expect, it } from "vitest";
import { createRendererRecovery } from "../../electron/rendererRecovery";

describe("createRendererRecovery", () => {
  it("leaves a clean exit alone", () => {
    expect(createRendererRecovery().next("clean-exit", 0)).toBe("ignore");
  });
  it("reloads three times in a minute, recreates once, then gives up", () => {
    const r = createRendererRecovery();
    expect([0, 1, 2].map((t) => r.next("crashed", t))).toEqual(["reload", "reload", "reload"]);
    expect(r.next("oom", 3)).toBe("recreate");
    expect(r.next("crashed", 4)).toBe("give-up");
  });
  it("forgets crashes older than a minute", () => {
    const r = createRendererRecovery();
    for (const t of [0, 1, 2]) r.next("crashed", t);
    expect(r.next("crashed", 60_002)).toBe("reload");
    for (const t of [60_003, 60_004]) r.next("crashed", t);
    expect(r.next("crashed", 60_005)).toBe("recreate");
    expect(r.next("crashed", 130_000)).toBe("reload");
  });
  it("starts over when asked to", () => {
    const r = createRendererRecovery();
    for (const t of [0, 1, 2, 3, 4]) r.next("crashed", t);
    r.reset();
    expect(r.next("crashed", 5)).toBe("reload");
  });
});
