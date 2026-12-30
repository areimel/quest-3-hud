import type * as fs from "node:fs";
import { existsSync } from "node:fs";
import { afterEach, describe, expect, it, vi } from "vitest";

import type { ServiceClient } from "../../src/service/client.ts";
import { connectToHost } from "../../src/service/connect.ts";
import { ensurePrivateDir } from "../../src/service/lock.ts";
import { listen } from "../../src/service/server.ts";
import { tempHome } from "./fixtures.ts";

vi.mock("node:fs", async (original) => ({
  ...(await original<typeof fs>()),
  chmodSync: vi.fn((path: string) => {
    if (path.endsWith(".sock")) throw new Error("no chmod here");
  }),
}));

const temp = tempHome();
afterEach(() => temp.remove());

describe("listen", () => {
  it("closes the listener when the socket cannot be made private", async () => {
    ensurePrivateDir(temp.paths.runtime);
    expect(temp.paths.socket.endsWith(".sock")).toBe(true);
    await expect(listen(temp.paths.socket, {} as ServiceClient)).rejects.toThrow("no chmod here");
    expect(existsSync(temp.paths.socket)).toBe(false);
    expect(await connectToHost(temp.paths)).toBeNull();
  });
});
