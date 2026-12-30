// The real `bin/hud`, over the real socket, against a host in a temporary HUD_HOME.
import { execFile, spawn } from "node:child_process";
import type { ChildProcess } from "node:child_process";
import { mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";
import { afterAll, beforeAll, describe, expect, it } from "vitest";

const at = (path: string) => fileURLToPath(new URL(path, import.meta.url));
const bin = at("../bin/hud");
const loader = at("../../../node_modules/tsx/dist/loader.mjs");

let home: string;
let host: ChildProcess;
const env = () => ({ ...(process.env as Record<string, string>), HUD_HOME: home });

function hud(args: string[], stdin = "") {
  return new Promise<{ code: number; out: string; err: string }>((resolve) => {
    const child = execFile(bin, args, { env: env() }, (error, out, err) =>
      resolve({ code: error ? Number(error.code) : 0, out, err }),
    );
    child.stdin!.end(stdin);
  });
}

beforeAll(async () => {
  home = await mkdtemp(join(tmpdir(), "hud-cli-"));
  host = spawn(process.execPath, ["--import", loader, at("./host.fixture.ts")], {
    env: env(),
    stdio: ["ignore", "pipe", "inherit"],
  });
  await new Promise((resolve) => host.stdout!.once("data", resolve));
}, 30_000);

afterAll(async () => {
  host.kill("SIGTERM");
  await new Promise((resolve) => host.once("exit", resolve));
  await rm(home, { recursive: true, force: true });
});

describe("end to end", { timeout: 30_000 }, () => {
  it("changes and reads data through the running host, with a quiet stderr", async () => {
    const created = await hud(["notes", "create-list", "--name", "Shop", "--json"]);
    expect([created.code, created.err]).toEqual([0, ""]);
    const lists = await hud(["notes", "lists"]);
    expect(lists.out).toContain("Shop");
    const added = await hud(["notes", "add-line", "--input", "-"], '{"listId":"Shop","text":"Tea"}');
    expect(added.code).toBe(0);
    expect((await hud(["notes", "delete-list", "--list-id", "Shop"])).code).toBe(4);
    expect((await hud(["notes", "get", "--list-id", "nowhere"])).code).toBe(3);
  });

  it("sees the host, and leaves it alone", async () => {
    expect((await hud(["service", "status", "--json"])).out).toContain('"running": true');
    const second = await hud(["service"]);
    expect([second.code, second.err]).toEqual([0, "The HUD service is already running.\n"]);
  });

  it("serves MCP over stdio and ends when the client leaves", async () => {
    const client = new Client({ name: "test", version: "1" });
    await client.connect(new StdioClientTransport({ command: bin, args: ["mcp"], env: env() }));
    const { tools } = await client.listTools();
    expect(tools.length).toBeGreaterThan(50);
    const result = await client.callTool({ name: "timer_get", arguments: {} });
    expect(result.isError).toBeFalsy();
    await client.close();
  });
});
