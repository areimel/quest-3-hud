import { describe, expect, it } from "vitest";

import { resolvePaths } from "../../src/service/paths.ts";
import type { SystemInfo } from "../../src/service/paths.ts";

const system = (env: SystemInfo["env"], platform: NodeJS.Platform = "linux"): SystemInfo => ({
  env,
  platform,
  home: "/home/u",
  tmp: "/tmp",
  uid: 1000,
});

describe("resolvePaths", () => {
  it("follows the XDG variables", () => {
    const paths = resolvePaths(
      system({ XDG_RUNTIME_DIR: "/run/user/1000", XDG_DATA_HOME: "/data" }),
    );
    expect(paths.socket).toBe("/run/user/1000/quest3hud/service.sock");
    expect(paths.data).toBe("/data/quest3hud");
    expect(paths.lock).toBe("/data/quest3hud/host.lock");
    expect(paths.log).toBe("/data/quest3hud/service.log");
  });

  it("falls back without them, ignoring relative values", () => {
    const paths = resolvePaths(system({ XDG_DATA_HOME: "relative" }));
    expect(paths.socket).toBe("/tmp/quest3hud-1000/service.sock");
    expect(paths.data).toBe("/home/u/.local/share/quest3hud");
  });

  it("puts everything under HUD_HOME", () => {
    const paths = resolvePaths(system({ HUD_HOME: "/x", XDG_RUNTIME_DIR: "/run/user/1000" }));
    expect(paths.socket).toBe("/x/run/service.sock");
    expect(paths.data).toBe("/x/data");
  });

  it("refuses a socket path the system cannot take, and Windows", () => {
    expect(() => resolvePaths(system({ HUD_HOME: `/${"a".repeat(120)}` }))).toThrow(/too long/);
    expect(() => resolvePaths(system({}, "win32"))).toThrow(/Windows/);
  });
});
