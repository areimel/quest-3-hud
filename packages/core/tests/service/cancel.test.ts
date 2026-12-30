// Cancelling a call over the socket: the client forgets it, the host is told, and work that
// belongs to that client stops.
import { createServer } from "node:net";
import { MockLanguageModelV4 } from "ai/test";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

import { createChatControl } from "../../src/ai/chat.ts";
import { createMemoryChatPersistence } from "../../src/ai/chatPersistence.ts";
import { chatOps } from "../../src/ops/chat.ts";
import type { OpEvent } from "../../src/ops/context.ts";
import { createRegistry } from "../../src/ops/registry.ts";
import { connectToHost } from "../../src/service/connect.ts";
import { startHost } from "../../src/service/host.ts";
import type { Host } from "../../src/service/host.ts";
import type { Registry } from "../../src/service/local.ts";
import { ensurePrivateDir } from "../../src/service/lock.ts";
import { protocolVersion } from "../../src/service/protocol.ts";
import type { SocketClient } from "../../src/service/socket-client.ts";
import { createContext, tempHome } from "./fixtures.ts";

type Part = Awaited<ReturnType<MockLanguageModelV4["doStream"]>>["stream"] extends ReadableStream<infer P>
  ? P
  : never;

let temp: ReturnType<typeof tempHome>;
let host: Host | undefined;
const clients: SocketClient[] = [];
/** The provider request's signal; it streams one word and then stalls. */
let provider: AbortSignal | undefined;

beforeEach(() => {
  temp = tempHome();
  provider = undefined;
});

afterEach(async () => {
  await Promise.all(clients.splice(0).map((client) => client.close()));
  await host?.close();
  host = undefined;
  temp.remove();
});

const model = new MockLanguageModelV4({
  doStream: async ({ abortSignal }) => {
    provider = abortSignal;
    return {
      stream: new ReadableStream<Part>({
        start(controller) {
          controller.enqueue({ type: "text-start", id: "1" });
          controller.enqueue({ type: "text-delta", id: "1", delta: "Half" });
          abortSignal?.addEventListener("abort", () => controller.error(abortSignal.reason));
        },
      }),
    };
  },
});

async function chatHost() {
  host = await startHost({
    paths: temp.paths,
    registry: createRegistry(chatOps, []) as Registry,
    graceMs: 50,
    createContext: async (env) => {
      const parts = await createContext(env);
      parts.context.chat = createChatControl({
        persistence: createMemoryChatPersistence(),
        settings: parts.context.settings,
        keys: { reveal: async () => "test-key" },
        env: {},
        createModel: () => model,
      });
      return parts;
    },
  });
  const client = (await connectToHost(temp.paths))!;
  clients.push(client);
  const thread = await host.client.invoke("chat.create", {});
  const threadId = (thread.output as { thread: { id: string } }).thread.id;
  return { client, threadId };
}

async function startReply(client: SocketClient, threadId: string) {
  const abort = new AbortController();
  const events: OpEvent[] = [];
  const call = client
    .invoke("chat.send", { threadId, text: "Go" }, { signal: abort.signal, onEvent: (e) => void events.push(e) })
    .catch((e: unknown) => e);
  await vi.waitFor(() => expect(events.length).toBeGreaterThan(0));
  return { abort, call };
}

const saved = async (threadId: string) => {
  const { output } = await host!.client.invoke("chat.get", { threadId });
  return (output as { messages: { role: string; text: string }[] }).messages.map((m) => m.text);
};

describe("cancelling over the socket", () => {
  it("stops the run on the host when the caller aborts", async () => {
    const { client, threadId } = await chatHost();
    const { abort, call } = await startReply(client, threadId);
    abort.abort();
    expect(await call).toMatchObject({ code: "unavailable", message: "Cancelled." });
    await vi.waitFor(() => expect(provider?.aborted).toBe(true));
    await vi.waitFor(async () => expect(await saved(threadId)).toEqual(["Go", "Half"]));
    // The connection is still good, and the thread takes another message.
    const again = await startReply(client, threadId);
    again.abort.abort();
    await again.call;
  });

  it("stops the runs of a client that disconnects", async () => {
    const { client, threadId } = await chatHost();
    const { call } = await startReply(client, threadId);
    await client.close();
    expect(await call).toMatchObject({ code: "unavailable" });
    await vi.waitFor(() => expect(provider?.aborted).toBe(true));
  });

  it("sends nothing new to a host that cannot read a cancel", async () => {
    ensurePrivateDir(temp.paths.runtime);
    let received = "";
    const old = createServer((socket) => {
      socket.on("data", (chunk) => {
        received += chunk;
        if (String(chunk).includes('"hello"')) {
          socket.write(`{"type":"hello","protocol":${protocolVersion}}\n`);
        }
      });
    });
    await new Promise<void>((resolve) => old.listen(temp.paths.socket, resolve));
    const client = (await connectToHost(temp.paths))!;
    const abort = new AbortController();
    const call = client.invoke("fake.hang", {}, { signal: abort.signal }).catch((e: unknown) => e);
    await vi.waitFor(() => expect(received).toContain("fake.hang"));
    abort.abort();
    expect(await call).toMatchObject({ message: "Cancelled." });
    await client.close();
    await new Promise((resolve) => old.close(resolve));
    expect(received).not.toContain('"cancel"');
  });
});
