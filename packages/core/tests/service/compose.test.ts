// The real context: what it starts, what it announces, its log, its end and the handover.
import { spawn } from "node:child_process";
import { once } from "node:events";
import { readFileSync, statSync } from "node:fs";
import { createServer } from "node:net";
import type { AddressInfo, Server } from "node:net";
import { join } from "node:path";

import { MockLanguageModelV4 } from "ai/test";
import { afterEach, beforeEach, describe, expect, it } from "vitest";

import { connectOrHost, connectToHost } from "../../src/service/connect.ts";
import { createCompanionContext } from "../../src/service/compose.ts";
import { createFileLogger } from "../../src/service/log.ts";
import type { SecretCipher } from "../../src/store/secrets.ts";
import { createRig, registry, waitFor } from "../e2e/fixtures.ts";
import type { Rig } from "../e2e/fixtures.ts";

let rig: Rig;
beforeEach(() => {
  rig = createRig();
});
afterEach(() => rig.cleanUp());

/** Stands in for Electron's safeStorage. */
const cipher: SecretCipher = {
  encrypt: (plain) => Buffer.from([...Buffer.from(plain)].map((byte) => byte ^ 0x5a)),
  decrypt: (data) => Buffer.from([...data].map((byte) => byte ^ 0x5a)).toString(),
};
const KEY = "sk-test-do-not-leak-123";

async function takePort(): Promise<Server> {
  const server = createServer().listen(0, "127.0.0.1");
  await once(server, "listening");
  return server;
}

const connects = (port: number) =>
  fetch(`http://127.0.0.1:${port}/v1/models`).then(
    () => true,
    () => false,
  );

describe("the link at launch", () => {
  it("reports a taken port without failing", async () => {
    const other = await takePort();
    const { port } = other.address() as AddressInfo;
    const pc = await rig.pc({ link: { listenHost: "127.0.0.1", port } });
    expect((await pc.client.invoke("link.status")).output.problem).toContain("in use");
    await expect(pc.client.invoke("pair.start")).rejects.toMatchObject({ code: "unavailable" });
    other.close();
  });

  it("stays off when the setting says so and nothing is paired", async () => {
    const first = await rig.pc();
    await first.client.invoke("settings.set", { startLinkAtLaunch: false });
    await first.host.close();
    await rig.pc();
    expect(await connects(first.port)).toBe(false);
  });
});

describe("closing", () => {
  it("stops listening and lets the next host open the data", async () => {
    const pc = await rig.pc();
    await pc.client.invoke("notes.addLine", { listId: "bench", text: "Stays" });
    expect(await connects(pc.port)).toBe(true);
    await pc.host.close();
    expect(await connects(pc.port)).toBe(false);
    await expect(pc.parts.context.store.list("notes")).rejects.toThrow();
    const next = await rig.pc();
    const bench = (await next.client.invoke("notes.get", { listId: "bench" })).output;
    expect(bench.lines.map((line) => line.text)).toContain("Stays");
  });
});

describe("the log", () => {
  it("names operations and ports, never keys or texts", async () => {
    const pc = await rig.pc({ cipher });
    await pc.client.invoke("ai.setKey", { provider: "anthropic", key: KEY });
    await pc.client.invoke("notes.addLine", { listId: "bench", text: "private words" });
    const offer = await pc.offer();
    const log = readFileSync(rig.temp.paths.log, "utf8");
    expect(log).toContain('"op":"ai.setKey"');
    for (const secret of [KEY, "private words", offer.code, offer.uri]) {
      expect(log).not.toContain(secret);
    }
    expect(statSync(rig.temp.paths.log).mode & 0o777).toBe(0o600);
  });

  it("keeps one earlier file", () => {
    const file = join(rig.temp.home, "small.log");
    const log = createFileLogger(file, () => 0, 200);
    for (let n = 0; n < 10; n++) log.info("Line", { n });
    expect(statSync(file).size).toBeLessThanOrEqual(200);
    expect(statSync(`${file}.1`).size).toBeLessThanOrEqual(200);
  });
});

describe("the assistant's tools", () => {
  const usage = {
    inputTokens: { total: 1, noCache: 1, cacheRead: 0, cacheWrite: 0 },
    outputTokens: { total: 1, text: 1, reasoning: 0 },
  };
  type Stream = Awaited<ReturnType<MockLanguageModelV4["doStream"]>>["stream"];
  type Part = Stream extends ReadableStream<infer P> ? P : never;
  const step = (...parts: Part[]) => ({
    stream: new ReadableStream<Part>({
      start(controller) {
        for (const part of parts) controller.enqueue(part);
        controller.close();
      },
    }),
  });
  const finish = (unified: "stop" | "tool-calls"): Part => ({
    type: "finish",
    finishReason: { unified, raw: undefined },
    usage,
  });

  it("announce what they change", async () => {
    const steps = [
      step(
        {
          type: "tool-call",
          toolCallId: "1",
          toolName: "settings_set",
          input: JSON.stringify({ appearance: "dark" }),
        },
        finish("tool-calls"),
      ),
      step(
        { type: "text-start", id: "1" },
        { type: "text-delta", id: "1", delta: "Done." },
        { type: "text-end", id: "1" },
        finish("stop"),
      ),
    ];
    const model = new MockLanguageModelV4({ doStream: async () => steps.shift()! });
    const pc = await rig.pc({ env: { ANTHROPIC_API_KEY: "k" }, createModel: () => model });
    const other = await rig.client();
    const heard: string[] = [];
    other.onMutation((name) => heard.push(name));
    const { thread } = (await pc.client.invoke("chat.create")).output;
    await pc.client.invoke("chat.send", { threadId: thread.id, text: "Dark, please" });
    await waitFor(() => heard.includes("chat.send"));
    expect(heard).toEqual(["chat.create", "settings.set", "chat.send"]);
  });
});

describe("closing during a reply", () => {
  it("stops it instead of waiting it out", async () => {
    let asked = false;
    const model = new MockLanguageModelV4({
      doStream: async ({ abortSignal }) => {
        asked = true;
        return new Promise<never>((_resolve, reject) =>
          abortSignal!.addEventListener("abort", () => reject(abortSignal!.reason)),
        );
      },
    });
    const pc = await rig.pc({ env: { ANTHROPIC_API_KEY: "k" }, createModel: () => model });
    const { thread } = (await pc.client.invoke("chat.create")).output;
    const reply = pc.client.invoke("chat.send", { threadId: thread.id, text: "Hello" });
    await waitFor(() => asked);
    const started = Date.now();
    await pc.host.close();
    expect(Date.now() - started).toBeLessThan(3000);
    await reply;
  });
});

describe("handover", () => {
  const desktop = () => ({
    paths: rig.temp.paths,
    preferHost: true,
    createContext: createCompanionContext({
      cipher,
      env: {},
      link: { listenHost: "127.0.0.1", port: 0 },
    }),
    registry,
    handleSignals: false,
  });

  it("takes over from a headless process, which exits", { timeout: 30_000 }, async () => {
    const script = join(import.meta.dirname, "child-companion.ts");
    const child = spawn(process.execPath, ["--import", "tsx", script], {
      env: { ...process.env, HUD_HOME: rig.temp.home },
      stdio: "ignore",
    });
    try {
      const exited = once(child, "exit");
      const cli = await waitFor(() => connectToHost(rig.temp.paths), 20_000);
      await cli.invoke("notes.addLine", { listId: "bench", text: "From the CLI" });
      await expect(cli.invoke("ai.setKey", { provider: "anthropic", key: KEY })).rejects.toThrow();
      const lost = new Promise<void>((resolve) => cli.onClose(resolve));

      const app = await connectOrHost(desktop());
      try {
        expect(app.role).toBe("host");
        await lost;
        expect((await exited)[0]).toBe(0);
        await app.invoke("ai.setKey", { provider: "anthropic", key: KEY });
        const bench = (await app.invoke("notes.get", { listId: "bench" })).output;
        expect(bench.lines.map((line) => line.text)).toContain("From the CLI");
      } finally {
        await app.close();
      }
    } finally {
      child.kill("SIGKILL");
    }
  });

  it("is refused by a host that can encrypt", async () => {
    await rig.pc({ cipher });
    const second = await connectOrHost(desktop());
    expect(second.role).toBe("client");
    expect((await second.invoke("settings.get")).output.appearance).toBe("system");
    await second.close();
  });

  it("is not asked for without preferHost", async () => {
    const pc = await rig.pc();
    const second = await connectOrHost({ ...desktop(), preferHost: false });
    expect(second.role).toBe("client");
    expect((await pc.client.invoke("settings.get")).output.appearance).toBe("system");
    await second.close();
  });
});
