// Across real processes: a spawned headless host, and the lock after it is killed.
import { execFileSync } from "node:child_process";
import { existsSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { afterEach, beforeEach, describe, expect, it } from "vitest";

import { connectOrHost } from "../../src/service/connect.ts";
import { startHost } from "../../src/service/host.ts";
import { createContext, registry, tempHome } from "./fixtures.ts";

const script = join(import.meta.dirname, "child-host.ts");
let temp: ReturnType<typeof tempHome>;
let spawn: { command: string; args: string[]; env: Record<string, string> };

/** The spawned hosts still alive; the temp folder in their arguments marks them as ours. */
function children(): number[] {
  try {
    return execFileSync("pgrep", ["-f", temp.home]).toString().trim().split("\n").map(Number);
  } catch {
    return [];
  }
}

beforeEach(() => {
  temp = tempHome();
  spawn = {
    command: process.execPath,
    args: ["--import", "tsx", script, temp.home],
    env: { HUD_HOME: temp.home },
  };
});

afterEach(() => {
  for (const pid of children()) process.kill(pid, "SIGKILL");
  temp.remove();
});

function hostPid() {
  return (JSON.parse(readFileSync(temp.paths.hostFile, "utf8")) as { pid: number }).pid;
}

describe("a spawned host", () => {
  it("serves, holds the lock, and is replaced after a crash", { timeout: 30_000 }, async () => {
    const both = await Promise.all(
      [1, 2].map(() => connectOrHost({ paths: temp.paths, spawn })),
    );
    const pid = hostPid();
    expect(pid).not.toBe(process.pid);
    expect(both.map((c) => c.role)).toEqual(["client", "client"]);
    expect((await both[0]!.invoke("fake.echo", { text: "x" })).output).toEqual({ text: "x" });
    await expect(startHost({ paths: temp.paths, createContext, registry })).rejects.toThrow(
      /already hosting/,
    );

    // The child that lost the race has left; otherwise it could take over after the kill.
    await expect.poll(children, { timeout: 10_000 }).toEqual([pid]);

    const lost = new Promise<void>((resolve) => both[0]!.onClose(resolve));
    process.kill(pid, "SIGKILL");
    await lost;
    await Promise.all(both.map((c) => c.close()));

    const next = await connectOrHost({ paths: temp.paths, createContext, registry });
    expect(next.role).toBe("host");
    await next.close();
  });

  it("shuts down cleanly on SIGTERM", { timeout: 30_000 }, async () => {
    const client = await connectOrHost({ paths: temp.paths, spawn });
    const lost = new Promise<void>((resolve) => client.onClose(resolve));
    process.kill(hostPid(), "SIGTERM");
    await lost;
    await expect.poll(() => existsSync(temp.paths.socket)).toBe(false);
    await client.close();
  });
});
