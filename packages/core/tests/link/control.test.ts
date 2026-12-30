// When pairing lets go of the listener it asked for.
import { protocol } from "@quest3hud/schema/contract";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { createLinkControl } from "../../src/link/control.ts";
import type { ControlDeps } from "../../src/link/control.ts";
import { createOfferBook } from "../../src/link/offers.ts";

beforeEach(() => void vi.useFakeTimers());
afterEach(() => void vi.useRealTimers());

function control() {
  const offers = createOfferBook(() => Date.now());
  const release = vi.fn(async () => {});
  const listener = {
    port: () => 47800,
    problem: () => null,
    ensure: async () => {},
    release,
    setPort: async () => {},
  };
  const deps: ControlDeps = {
    offers,
    hub: {} as ControlDeps["hub"],
    deviceId: "pc_ffeeddccbbaa9988",
    pcName: async () => "PC",
    addresses: () => ["192.168.1.20"],
    listener,
  };
  return { offers, release, link: createLinkControl(deps) };
}

describe("an offer that expires unused", () => {
  it("releases the listener", async () => {
    const { link, release } = control();
    await link.startPairing();
    await vi.advanceTimersByTimeAsync(protocol.offerLifetimeMs - 1);
    expect(release).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(1001);
    expect(release).toHaveBeenCalledTimes(1);
  });

  it("is judged by the newest offer", async () => {
    const { link, release } = control();
    await link.startPairing();
    await vi.advanceTimersByTimeAsync(protocol.offerLifetimeMs - 1000);
    await link.startPairing();
    await vi.advanceTimersByTimeAsync(2000);
    expect(release).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(protocol.offerLifetimeMs);
    expect(release).toHaveBeenCalledTimes(1);
  });

  it("releases nothing when it was used", async () => {
    const { link, offers, release } = control();
    await link.startPairing();
    offers.use();
    await vi.advanceTimersByTimeAsync(protocol.offerLifetimeMs);
    expect(release).not.toHaveBeenCalled();
  });
});
