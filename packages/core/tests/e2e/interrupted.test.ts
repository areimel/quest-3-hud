// A link that goes in the middle of something: a sync with documents still to come, and a picture
// half uploaded. The next connect has to finish the job.
import { readFile } from "node:fs/promises";
import { request as httpRequest } from "node:http";

import type { NoteList } from "@quest3hud/schema/documents/notes";
import type { Scan } from "@quest3hud/schema/documents/scan";
import { protocol } from "@quest3hud/schema/contract";
import { afterEach, beforeEach, describe, expect, it } from "vitest";

import { RED_JPEG } from "../../src/sim/fixtures.ts";
import type { SimulatedHeadset } from "../../src/sim/headset.ts";
import { networkTransport } from "../../src/sim/transport.ts";
import type { HttpRequest, LinkSocket, Transport } from "../../src/sim/transport.ts";
import { createRig, expectConverged, pair, waitFor } from "./fixtures.ts";
import type { Pc, Rig } from "./fixtures.ts";

let rig: Rig;
beforeEach(() => {
  rig = createRig();
});
afterEach(() => rig.cleanUp());

/** Sends half of the body with the whole length announced, then drops the connection. */
function sendHalf(url: string, { method, headers, body }: HttpRequest): Promise<never> {
  const bytes = body as Uint8Array;
  return new Promise((_resolve, reject) => {
    const outgoing = httpRequest(url, {
      method,
      headers: { ...headers, "content-length": String(bytes.length) },
    });
    outgoing.on("error", () => {});
    outgoing.write(bytes.subarray(0, bytes.length >> 1), () =>
      setTimeout(() => {
        outgoing.destroy();
        reject(new Error("the connection was lost"));
      }, 50),
    );
  });
}

/** The real network, with faults that a test arms once the headset is paired. */
function faultyNetwork() {
  const fault = {
    /** The link goes after this many `sync.docs` have arrived; the rest are never seen. */
    afterReceiving: 0,
    /** The link goes once this many `sync.docs` have left. */
    afterSending: 0,
    /** The next upload stops half way, with or without the link going too. */
    upload: undefined as "request" | "link" | undefined,
  };
  let link: LinkSocket | undefined;
  const isDocs = (text: string) => (JSON.parse(text) as { type: string }).type === "sync.docs";

  function wrap(inner: LinkSocket): LinkSocket {
    let received = 0;
    let sent = 0;
    let cut = false;
    const drop = () => {
      cut = true;
      inner.close(protocol.closeCodes.normal);
    };
    return {
      send(text) {
        if (cut) return;
        inner.send(text);
        if (fault.afterSending && isDocs(text) && ++sent === fault.afterSending) {
          fault.afterSending = 0;
          drop();
        }
      },
      async next(timeoutMs) {
        const closed = { kind: "closed", code: protocol.closeCodes.normal } as const;
        if (cut) return closed;
        const got = await inner.next(timeoutMs);
        if (got.kind !== "message" || !fault.afterReceiving || !isDocs(got.text)) return got;
        if (++received <= fault.afterReceiving) return got;
        fault.afterReceiving = 0;
        drop();
        return closed;
      },
      close: (code) => inner.close(code),
    };
  }

  const transport: Transport = {
    connect: async (url, timeoutMs) => (link = wrap(await networkTransport.connect(url, timeoutMs))),
    async request(url, request) {
      const mode = request.method === "PUT" ? fault.upload : undefined;
      if (!mode) return networkTransport.request(url, request);
      fault.upload = undefined;
      try {
        return await sendHalf(url, request);
      } finally {
        if (mode === "link") link?.close(protocol.closeCodes.normal);
      }
    },
  };
  return { fault, transport };
}

/** More than one message holds, so that a sync can stop between two. */
const SCANS = protocol.maxDocumentsPerMessage + 30;

const notesOf = (headset: SimulatedHeadset, ids: string[]) =>
  ids.map((id) => (headset.get(`scan/${id}`)!.body as Scan).notes);

async function pairedWithScans(pc: Pc, headset: SimulatedHeadset): Promise<string[]> {
  const ids = Array.from({ length: SCANS }, (_, i) => headset.addScan({ label: `part ${i}` }));
  await pair(pc, headset);
  await waitFor(async () => (await pc.client.invoke("catalog.list")).output.total === SCANS);
  return ids;
}

const lines = (headset: SimulatedHeadset, list: string) =>
  (headset.get(`notes/${list}`)!.body as NoteList).lines.map((line) => line.text);

async function reconnectAndCompare(pc: Pc, headset: SimulatedHeadset): Promise<void> {
  await headset.connect();
  await headset.waitForIdle();
  await waitFor(() => expectConverged(pc, headset).then(() => true));
}

describe("a link that drops in the middle of a sync", () => {
  it("towards the headset is finished by the next one, with later edits from both sides", async () => {
    const { fault, transport } = faultyNetwork();
    const pc = await rig.pc();
    const headset = rig.headset({ transport });
    const ids = await pairedWithScans(pc, headset);
    await headset.disconnect();
    for (const id of ids) await pc.client.invoke("catalog.update", { id, notes: "From the PC" });
    headset.addNoteLine("bench", "Offline on the headset");

    fault.afterReceiving = 1;
    await headset.connect();
    await waitFor(() => headset.status === "disconnected");
    const arrived = notesOf(headset, ids).filter((notes) => notes === "From the PC");
    expect(arrived).toHaveLength(protocol.maxDocumentsPerMessage);

    await pc.client.invoke("notes.addLine", { listId: "to-do", text: "Offline on the PC" });
    headset.deleteScan(ids[0]!);
    await reconnectAndCompare(pc, headset);

    expect(notesOf(headset, ids.slice(1)).every((notes) => notes === "From the PC")).toBe(true);
    expect(headset.get(`scan/${ids[0]}`)!.deleted).toBe(true);
    expect((await pc.client.invoke("catalog.list")).output.total).toBe(SCANS - 1);
    expect(lines(headset, "bench")).toContain("Offline on the headset");
    expect(lines(headset, "to-do")).toContain("Offline on the PC");
  });

  it("towards the PC is finished by the next one, with later edits from both sides", async () => {
    const { fault, transport } = faultyNetwork();
    const pc = await rig.pc();
    const headset = rig.headset({ transport });
    await pair(pc, headset);
    await headset.disconnect();
    const ids = Array.from({ length: SCANS }, (_, i) => headset.addScan({ label: `part ${i}` }));
    await pc.client.invoke("notes.addLine", { listId: "to-do", text: "Offline on the PC" });

    fault.afterSending = 1;
    await headset.connect();
    await waitFor(() => headset.status === "disconnected");
    const total = async () => (await pc.client.invoke("catalog.list")).output.total;
    await waitFor(async () => (await total()) === protocol.maxDocumentsPerMessage);

    await pc.client.invoke("prefs.set", { brightness: 0.5 });
    headset.addNoteLine("bench", "Offline on the headset");
    await reconnectAndCompare(pc, headset);

    expect(await total()).toBe(ids.length);
    expect(headset.get("prefs")!.body).toMatchObject({ brightness: 0.5 });
    expect(lines(headset, "bench")).toContain("Offline on the headset");
    expect(lines(headset, "to-do")).toContain("Offline on the PC");
  });
});

describe("an interrupted picture upload", () => {
  const jpeg = Buffer.concat([RED_JPEG, Buffer.alloc(600_000, 7)]);

  for (const [name, mode] of [
    ["by the link dropping", "link"],
    ["by the request failing while the link stays", "request"],
  ] as const) {
    it(`${name} is made good at the next connect`, async () => {
      const { fault, transport } = faultyNetwork();
      const pc = await rig.pc();
      const headset = rig.headset({ transport });
      const logged: string[] = [];
      headset.onLog((line) => logged.push(line));
      await pair(pc, headset);

      fault.upload = mode;
      const id = headset.addScan({ label: "scissors", jpeg });
      await waitFor(() => logged.includes(`picture upload ${id}: failed`));
      const picture = async () => (await pc.client.invoke("catalog.picture", { id })).output.path;
      expect(await picture()).toBeNull();
      if (mode === "link") await waitFor(() => headset.status === "disconnected");
      else expect(headset.status).toBe("connected");

      await headset.disconnect();
      await headset.connect();
      const path = await waitFor(picture);
      expect((await readFile(path)).equals(jpeg)).toBe(true);
      await headset.waitForIdle();
      await expectConverged(pc, headset);
    });
  }
});
