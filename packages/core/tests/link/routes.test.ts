import { request as httpRequest } from "node:http";
import { setTimeout as sleep } from "node:timers/promises";
import { protocol } from "@quest3hud/schema/contract";
import {
  deriveDescriberKey,
  deriveHttpKey,
  randomNonce,
  sha256,
} from "@quest3hud/schema/link/crypto";
import { signHttpRequest } from "@quest3hud/schema/link/httpSign";
import { afterEach, describe, expect, it } from "vitest";
import { withStoreLock } from "../../src/ops/context.ts";
import { jpeg, scan } from "../store/fixtures.ts";
import { HS, linkFixtures } from "./fixtures.ts";

const fixtures = linkFixtures();
afterEach(() => fixtures.cleanUp());

const secret = randomNonce();
const key = `Bearer ${deriveDescriberKey(secret)}`;

interface Sent {
  method?: string;
  headers?: Record<string, string>;
  body?: Uint8Array | string;
}

/** node:http rather than fetch, which fails when the reply comes before the body is sent. */
function call(url: string, { method = "GET", headers = {}, body }: Sent = {}) {
  return new Promise<{ status: number; body: Buffer }>((resolve, reject) => {
    let answered = false;
    const request = httpRequest(url, { method, headers }, (response) => {
      answered = true;
      const chunks: Buffer[] = [];
      response.on("data", (chunk: Buffer) => chunks.push(chunk));
      response.on("end", () =>
        resolve({ status: response.statusCode ?? 0, body: Buffer.concat(chunks) }),
      );
    });
    request.on("error", (error) => {
      if (!answered) reject(error);
    });
    request.end(body);
  });
}

async function start(describer?: Parameters<typeof fixtures.start>[0]) {
  const running = await fixtures.start(describer);
  await running.store.devices.save({ deviceId: HS, name: "Quest 3", secret });
  return running;
}

describe("describer routes", () => {
  it("wants the paired headset's key", async () => {
    let called = 0;
    const handler = async () => ({ status: 200, body: { called: ++called } });
    const { base, store, logs } = await start({
      describer: { handleModels: handler, handleChatCompletions: handler },
    });
    for (const authorization of ["", "Bearer q3h_wrong", "Basic abc"]) {
      const reply = await call(`${base}/v1/models`, { headers: { authorization } });
      expect(reply.status).toBe(401);
      expect(JSON.parse(reply.body.toString()).error.type).toBe("unauthorized");
    }
    expect((await call(`${base}/v1/chat/completions`, { method: "POST", body: "{}" })).status).toBe(401);
    expect(called).toBe(0);
    expect((await call(`${base}/v1/models`, { headers: { authorization: key } })).status).toBe(200);
    await store.devices.remove();
    expect((await call(`${base}/v1/models`, { headers: { authorization: key } })).status).toBe(401);
    expect(logs.join("\n")).not.toContain("q3h_");
  });

  it("passes the parsed body on, and refuses junk and a long one", async () => {
    const bodies: unknown[] = [];
    const { base, logs } = await start({
      describer: {
        handleModels: async () => ({ status: 200, body: {} }),
        handleChatCompletions: async (body) => {
          bodies.push(body);
          return { status: 503, body: { error: { message: "No provider.", type: "x" } } };
        },
      },
    });
    const post = (body: string) =>
      call(`${base}/v1/chat/completions`, {
        method: "POST",
        headers: { authorization: key, "content-type": "application/json" },
        body,
      });
    expect((await post('{"model":"default","private-words":1}')).status).toBe(503);
    expect(bodies).toEqual([{ model: "default", "private-words": 1 }]);
    expect((await post("{not json")).status).toBe(400);
    expect((await post(`"${"a".repeat(protocol.maxDescriberBodyBytes)}"`)).status).toBe(413);
    expect(bodies).toHaveLength(1);
    expect(logs.join("\n")).not.toContain("private-words");
  });

  it("gives up at the deadline and aborts the handler", async () => {
    let aborted = false;
    const { base } = await start({
      describerDeadlineMs: 30,
      describer: {
        handleModels: async () => ({ status: 200, body: {} }),
        handleChatCompletions: (_body, signal) =>
          new Promise(() => signal?.addEventListener("abort", () => (aborted = true))),
      },
    });
    const reply = await call(`${base}/v1/chat/completions`, {
      method: "POST",
      headers: { authorization: key },
      body: "{}",
    });
    expect(reply.status).toBe(504);
    expect(aborted).toBe(true);
  });
});

describe("picture routes", () => {
  const picture = jpeg(64);
  const path = "/v1/scans/abc/picture";

  function signed(method: string, at = path, body?: Uint8Array, timeMs = Date.now()) {
    return signHttpRequest(deriveHttpKey(secret), {
      method,
      path: at,
      deviceId: HS,
      timeMs,
      ...(body ? { body } : {}),
    });
  }

  async function withScan(document: object = scan("abc")) {
    const stored: string[] = [];
    const running = await start({ onPictureStored: (id) => stored.push(id) });
    await running.store.documents.commit([{ id: "scan/abc", body: document }]);
    const put = (body: Uint8Array, at = path) =>
      call(running.base + at, { method: "PUT", headers: signed("PUT", at, body), body });
    const get = (at = path) => call(running.base + at, { headers: signed("GET", at) });
    return { ...running, stored, put, get };
  }

  it("takes a signed PUT and gives it back to a signed GET", async () => {
    const { put, get, stored } = await withScan();
    expect((await get()).status).toBe(404);
    expect((await put(picture)).status).toBe(204);
    expect((await put(picture)).status).toBe(204);
    expect(stored).toEqual(["abc"]);
    const reply = await get();
    expect(reply.status).toBe(200);
    expect(new Uint8Array(reply.body)).toEqual(picture);
  });

  it("serves no picture of a scan that is not live", async () => {
    const { put, get, store } = await withScan();
    await store.pictures.write("ghost", picture);
    expect((await get("/v1/scans/ghost/picture")).status).toBe(404);
    expect((await put(picture)).status).toBe(204);
    // A file that outlived its scan, as an upload racing a delete used to leave it.
    await store.documents.commit([{ id: "scan/abc", deleted: true }]);
    await store.pictures.write("abc", picture);
    expect((await get()).status).toBe(404);
  });

  it("keeps no picture of a scan deleted while its upload was being stored", async () => {
    const { put, store, stored } = await withScan();
    const write = store.pictures.write;
    let deleted: Promise<unknown> = Promise.resolve();
    store.pictures.write = async (scanId, data) => {
      // As the delete operation does it: under the store lock.
      deleted = withStoreLock(store.documents, () =>
        store.documents.commit([{ id: "scan/abc", deleted: true }]),
      );
      await sleep(50);
      return write(scanId, data);
    };
    await put(picture);
    await deleted;
    expect(stored.length).toBeLessThanOrEqual(1);
    expect(await store.pictures.info("abc")).toBeNull();
  });

  it("refuses an upload whose scan is deleted before it is stored", async () => {
    const { put, store, stored } = await withScan();
    let release = () => {};
    const held = withStoreLock(store.documents, async () => {
      await new Promise<void>((resolve) => (release = resolve));
      await store.documents.commit([{ id: "scan/abc", deleted: true }]);
    });
    const reply = put(picture);
    await sleep(50);
    release();
    await held;
    expect((await reply).status).toBe(404);
    expect(stored).toEqual([]);
    expect(await store.pictures.info("abc")).toBeNull();
  });

  it("refuses bad signatures, replays, a wrong clock and strangers", async () => {
    const { base } = await withScan();
    const get = async (headers: Record<string, string>) => {
      const reply = await call(base + path, { headers });
      return [reply.status, JSON.parse(reply.body.toString()).error.type];
    };
    const good = signed("GET");
    expect((await get({ ...good, "x-q3hud-signature": "A".repeat(43) }))).toEqual([401, "bad-signature"]);
    expect(await get(signed("GET", "/v1/scans/other/picture"))).toEqual([401, "bad-signature"]);
    expect(await get(good)).toEqual([404, "not-found"]);
    expect(await get(good)).toEqual([401, "bad-signature"]);
    const skewed = signed("GET", path, undefined, Date.now() - protocol.httpMaxSkewMs - 5000);
    expect(await get(skewed)).toEqual([401, "clock-skew"]);
    expect(await get({})).toEqual([401, "bad-signature"]);
  });

  it("refuses a long body, one that is no JPEG or the wrong one, and unknown scans", async () => {
    const document = { ...scan("abc"), picture: { sha256: sha256(picture).toString("hex"), bytes: 64 } };
    const { put, get, store, base } = await withScan(document);
    expect((await put(jpeg(protocol.maxPictureBytes + 1))).status).toBe(413);
    // Without a declared length, so the limit is met while the body streams in.
    const chunked = await new Promise<number>((resolve, reject) => {
      const request = httpRequest(
        base + path,
        { method: "PUT", headers: signed("PUT") },
        (response) => resolve(response.resume().statusCode ?? 0),
      );
      request.on("error", reject);
      request.write(Buffer.alloc(protocol.maxPictureBytes));
      request.write(Buffer.alloc(1024));
    });
    expect(chunked).toBe(413);
    expect((await put(new Uint8Array(32))).status).toBe(415);
    expect((await put(jpeg(32))).status).toBe(409);
    expect((await put(picture, "/v1/scans/nope/picture")).status).toBe(404);
    for (const unsafe of ["/v1/scans/a%2F..%2Fb/picture", "/v1/scans/../picture"]) {
      expect((await get(unsafe)).status).toBe(404);
    }
    expect(await store.pictures.info("abc")).toBeNull();
  });
});
