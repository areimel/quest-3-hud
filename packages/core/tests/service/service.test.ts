import { chmodSync, existsSync, renameSync, statSync, writeFileSync } from "node:fs";
import { createConnection, createServer } from "node:net";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

import { OpError } from "../../src/ops/errors.ts";
import type { ChangeEvent, OpEvent } from "../../src/ops/context.ts";
import type { ServiceClient } from "../../src/service/client.ts";
import { connectOrHost, connectToHost } from "../../src/service/connect.ts";
import { HostRunningError, startHost } from "../../src/service/host.ts";
import type { Host } from "../../src/service/host.ts";
import { ensurePrivateDir } from "../../src/service/lock.ts";
import { maxFrameBytes } from "../../src/service/protocol.ts";
import { createContext, registry, tempHome } from "./fixtures.ts";

let temp: ReturnType<typeof tempHome>;
const hosts: Host[] = [];
const clients: ServiceClient[] = [];

beforeEach(() => {
  temp = tempHome();
});

afterEach(async () => {
  await Promise.all(clients.splice(0).map((client) => client.close()));
  await Promise.all(hosts.splice(0).map((host) => host.close()));
  temp.remove();
});

async function host(graceMs = 50) {
  const started = await startHost({ paths: temp.paths, createContext, registry, graceMs });
  hosts.push(started);
  return started;
}

async function client() {
  const connected = await connectToHost(temp.paths);
  if (!connected) throw new Error("no host");
  clients.push(connected);
  return connected;
}

describe("the service over its socket", () => {
  it("round-trips a call and maps typed errors", async () => {
    await host();
    const c = await client();
    expect(c.role).toBe("client");
    expect(await c.invoke("fake.echo", { text: "hi" })).toEqual({
      output: { text: "hi" },
      mutated: false,
    });
    const refused = await c.invoke("fake.refuse").catch((e: unknown) => e);
    expect(refused).toBeInstanceOf(OpError);
    expect(refused).toMatchObject({ code: "refused", message: "Not allowed here." });
    await expect(c.invoke("fake.nothing")).rejects.toMatchObject({ code: "not_found" });
    await expect(c.invoke("fake.echo", {})).rejects.toMatchObject({ code: "invalid" });
    expect((await c.describeOps()).map((op) => op.name)).toContain("fake.stream");
  });

  it("delivers events in order, then the result", async () => {
    const h = await host();
    for (const c of [h.client, await client()]) {
      const seen: string[] = [];
      const onEvent = (event: OpEvent) => {
        if (event.type === "chat.delta") seen.push(event.text);
      };
      const result = await c.invoke("fake.stream", {}, { onEvent });
      seen.push("result");
      expect(result.output).toEqual({ done: true });
      expect(seen).toEqual(["a", "b", "c", "result"]);
    }
  });

  it("tells every client of a change made through one", async () => {
    const h = await host();
    const a = await client();
    const b = await client();
    const changes: ChangeEvent[][] = [[], []];
    const mutations: string[] = [];
    b.onChange((event) => changes[0]!.push(event));
    h.client.onChange((event) => changes[1]!.push(event));
    b.onMutation((name) => mutations.push(name));
    // A round trip each, so b's subscription is in place.
    await b.describeOps();
    await a.invoke("fake.write", { text: "milk" });
    const expected = [{ ids: ["notes/a"], origin: "local" }];
    await vi.waitFor(() => expect(changes).toEqual([expected, expected]));
    await vi.waitFor(() => expect(mutations).toEqual(["fake.write"]));
  });

  it("stops waiting when the signal aborts", async () => {
    await host();
    const c = await client();
    const abort = new AbortController();
    const call = c.invoke("fake.hang", {}, { signal: abort.signal });
    abort.abort();
    await expect(call).rejects.toMatchObject({ code: "unavailable" });
  });

  it("logs names and codes, never inputs", async () => {
    const lines: string[] = [];
    const started = await startHost({
      paths: temp.paths,
      registry,
      createContext: async (env) => {
        const parts = await createContext(env);
        const record = (message: string, fields?: object) =>
          void lines.push(message + JSON.stringify(fields));
        parts.context.log = { info: record, warn: record, error: record };
        return parts;
      },
    });
    hosts.push(started);
    await started.client.invoke("fake.echo", { text: "SECRET" });
    expect(lines.join()).toContain("fake.echo");
    expect(lines.join()).not.toContain("SECRET");
  });
});

describe("the single host", () => {
  it("is private to the user", async () => {
    await host();
    expect(statSync(temp.paths.runtime).mode & 0o777).toBe(0o700);
    expect(statSync(temp.paths.socket).mode & 0o777).toBe(0o600);
  });

  it("refuses a socket folder others can open", async () => {
    await host();
    chmodSync(temp.paths.runtime, 0o755);
    await expect(connectToHost(temp.paths)).rejects.toMatchObject({ code: "unauthorized" });
  });

  it("cannot be started twice; connectOrHost then returns a client", async () => {
    await host();
    await expect(
      startHost({ paths: temp.paths, createContext, registry }),
    ).rejects.toBeInstanceOf(HostRunningError);
    const second = await connectOrHost({ paths: temp.paths, createContext, registry });
    clients.push(second);
    expect(second.role).toBe("client");
  });

  it("is one of several that start at once", async () => {
    const all = await Promise.all(
      [1, 2, 3].map(() =>
        connectOrHost({ paths: temp.paths, createContext, registry, graceMs: 50 }),
      ),
    );
    expect(all.filter((c) => c.role === "host")).toHaveLength(1);
    clients.push(...all.sort((a) => (a.role === "client" ? -1 : 1)));
  });

  it("is found through the host file when the socket is elsewhere", async () => {
    await host();
    const elsewhere = { ...temp.paths, runtime: `${temp.home}/o`, socket: `${temp.home}/o/s` };
    const found = await connectToHost(elsewhere);
    expect(found?.role).toBe("client");
    await found?.close();
  });

  it("takes over a stale socket file", async () => {
    ensurePrivateDir(temp.paths.runtime);
    // A listener that dies without tidying up leaves a socket file that refuses.
    const dead = createServer();
    await new Promise<void>((resolve) => dead.listen(`${temp.paths.socket}.x`, resolve));
    renameSync(`${temp.paths.socket}.x`, temp.paths.socket);
    await new Promise((resolve) => dead.close(resolve));
    expect(existsSync(temp.paths.socket)).toBe(true);
    expect(await connectToHost(temp.paths)).toBeNull();
    await host();
    expect((await (await client()).invoke("fake.echo", { text: "x" })).output).toEqual({
      text: "x",
    });
  });

  it("takes over a plain file left at the socket path", async () => {
    ensurePrivateDir(temp.paths.runtime);
    writeFileSync(temp.paths.socket, "");
    await host();
    await client();
  });

  it("drops an oversized frame and lives on", async () => {
    await host();
    const raw = createConnection(temp.paths.socket);
    let received = "";
    raw.on("data", (chunk) => (received += chunk));
    raw.on("error", () => {});
    const ended = new Promise((resolve) => raw.on("close", resolve));
    raw.write(Buffer.alloc(maxFrameBytes + 1, "a"));
    await ended;
    expect(received).toContain("too large");
    const c = await client();
    await expect(
      c.invoke("fake.echo", { text: "a".repeat(maxFrameBytes) }),
    ).rejects.toMatchObject({ code: "invalid" });
    expect((await c.invoke("fake.echo", { text: "ok" })).output).toEqual({ text: "ok" });
  });

  it("drops junk and another protocol version", async () => {
    await host();
    for (const line of ["nonsense\n", '{"type":"invoke","id":1,"name":"fake.echo"}\n']) {
      const raw = createConnection(temp.paths.socket);
      let received = "";
      raw.on("data", (chunk) => (received += chunk));
      raw.write(line);
      await new Promise((resolve) => raw.on("close", resolve));
      expect(received).toContain('"fatal"');
    }
    await client();
  });

  it("is refused by a client when its version differs", async () => {
    ensurePrivateDir(temp.paths.runtime);
    const other = createServer((s) => s.resume().end('{"type":"hello","protocol":99}\n'));
    await new Promise<void>((resolve) => other.listen(temp.paths.socket, resolve));
    await expect(connectToHost(temp.paths)).rejects.toThrow(/protocol 99/);
    await new Promise((resolve) => other.close(resolve));
  });

  it("removes its socket on close and can start again", async () => {
    const h = await host();
    await h.client.close();
    await h.closed;
    expect(existsSync(temp.paths.socket)).toBe(false);
    expect(existsSync(temp.paths.hostFile)).toBe(false);
    await host();
  });

  it("fails a running call clearly when it goes away", async () => {
    const h = await host();
    const c = await client();
    let lost = false;
    c.onClose(() => (lost = true));
    const call = c.invoke("fake.hang").catch((e: unknown) => e);
    await c.describeOps();
    await h.close();
    expect(await call).toMatchObject({ code: "unavailable" });
    expect(lost).toBe(true);
    await expect(c.invoke("fake.echo", { text: "x" })).rejects.toMatchObject({
      code: "unavailable",
    });
  });
});
