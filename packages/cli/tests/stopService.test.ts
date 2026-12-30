import type { SocketClient } from "@quest3hud/core/service/socket-client";
import { describe, expect, it } from "vitest";

import { fakeIo, fakeService, hud } from "./helpers.ts";

/** A `find` over a host that answers the handover with `accepted` and leaves if it agreed. */
function host(accepted: boolean) {
  const service = fakeService();
  let running = true;
  const client: SocketClient = {
    ...service.client,
    requestHandover: async () => {
      running = !accepted;
      return accepted;
    },
  };
  return async () => (running ? { client, socket: "/tmp/s" } : null);
}

const stop = (find: ReturnType<typeof host>) =>
  hud(["service", "stop", "--json"], fakeService(), fakeIo(), { find });

describe("hud service stop", () => {
  it("stops a headless host", async () => {
    const result = await stop(host(true));
    expect(result.code).toBe(0);
    expect(JSON.parse(result.out)).toEqual({ running: false, stopped: true });
  });

  it("leaves the desktop app's host and says to quit the app", async () => {
    const result = await stop(host(false));
    expect(result.code).toBe(5);
    expect(result.out).toContain("Quit the app");
  });

  it("is content when nothing runs", async () => {
    const result = await stop(async () => null);
    expect(result.code).toBe(0);
    expect(JSON.parse(result.out)).toEqual({ running: false, stopped: false });
  });
});
