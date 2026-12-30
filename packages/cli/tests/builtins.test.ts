import { defineOp } from "@quest3hud/core/ops/types";
import { describe, expect, it, vi } from "vitest";
import { z } from "zod";

import { fakeHeadset, pairHeadset } from "../src/pairing.ts";
import { fakeIo, fakeService, hud } from "./helpers.ts";

const offer = {
  uri: "q3hud://pair?x", addresses: ["192.168.1.2"], port: 47800, code: "AAAA-BBBB",
  expiresAtMs: 1,
};

// Stand-ins with the names and shapes of the pairing operations.
function pairService(states: string[]) {
  const op = (name: `${string}.${string}`, run: () => Record<string, unknown>) =>
    defineOp({
      name,
      summary: name,
      input: z.object({}),
      output: z.looseObject({}),
      mutates: false,
      destructive: false,
      run,
    });
  return fakeService({
    ops: [
      op("pair.start", () => offer),
      op("pair.cancel", () => ({ ok: true })),
      op("pair.status", () => ({ offer: states.shift() ?? "open", headset: null })),
    ],
  });
}

describe("hud pair", () => {
  it("shows the offer and waits until it is used", async () => {
    const io = fakeIo();
    const code = await pairHeadset(pairService(["open", "used"]).client, io, false, 1);
    expect(code).toBe(0);
    expect(io.out).toContain("AAAA-BBBB");
    expect(io.out).toContain("offer: used");
  });

  it("fails when the offer expires, and cancels on Ctrl-C", async () => {
    await expect(pairHeadset(pairService(["expired"]).client, fakeIo(), false, 1)).rejects.toThrow(
      "expired",
    );
    const io = fakeIo();
    const service = pairService([]);
    const running = pairHeadset(service.client, io, false, 1);
    await vi.waitFor(() => expect(service.calls.length).toBeGreaterThan(1));
    io.interrupt();
    expect(await running).toBe(130);
    expect(service.calls.at(-1)?.name).toBe("pair.cancel");
  });
});

describe("hud dev fake-headset", () => {
  it("asks for an offer when given nothing", async () => {
    const run = vi.fn(async () => {});
    const service = pairService([]);
    await fakeHeadset({}, { io: fakeIo(), connect: async () => service.client, run });
    expect(run).toHaveBeenCalledWith(expect.objectContaining({ uri: offer.uri }));
    expect(service.closes()).toBe(1);
  });

  it("uses what it is given", async () => {
    const run = vi.fn(async () => {});
    const args = ["dev", "fake-headset", "--address", "10.0.0.1", "--port", "5", "--code", "C"];
    const result = await hud(args, fakeService(), fakeIo(), { runFakeHeadset: run });
    expect(result.code).toBe(0);
    expect(run).toHaveBeenCalledWith(
      expect.objectContaining({ address: "10.0.0.1", port: 5, code: "C", uri: undefined }),
    );
  });
});

describe("hud service", () => {
  it("exits when another host is running", async () => {
    const service = fakeService();
    const other = { ...service.client, role: "client" as const };
    const result = await hud(["service"], service, fakeIo(), { host: async () => other });
    expect(result.code).toBe(0);
    expect(result.err).toContain("already running");
  });

  it("says whether one is running", async () => {
    const result = await hud(["service", "status", "--json"], fakeService());
    expect(JSON.parse(result.out)).toEqual({ running: false });
  });
});
