import { describe, expect, it } from "vitest";
import { linkStatusOf } from "../../renderer/data/linkModel";

const base = { connected: false, headset: null, port: 1, lastSyncMs: null, rejected: [] };

describe("linkStatusOf", () => {
  it("unknown, unpaired, offline and connected", () => {
    expect(linkStatusOf(null)).toEqual({ state: "unknown" });
    expect(linkStatusOf(base)).toEqual({ state: "unpaired" });
    const headset = { deviceId: "hs_1", name: "Quest" };
    expect(linkStatusOf({ ...base, headset })).toMatchObject({ state: "offline", deviceName: "Quest" });
    expect(linkStatusOf({ ...base, headset, connected: true })).toMatchObject({ state: "connected" });
  });
});
