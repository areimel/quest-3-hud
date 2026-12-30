// A link server on 127.0.0.1 over a real store, with a fake sync session, and the headset's
// side of the handshake written with the schema's crypto.
import { PROTOCOL_VERSION } from "@quest3hud/schema/contract";
import type { HandshakeMode } from "@quest3hud/schema/contract";
import {
  buildTranscript,
  deriveCodeKey,
  deriveDeviceSecret,
  deriveProofKey,
  makeProof,
  randomNonce,
  toBase64url,
  verifyProof,
} from "@quest3hud/schema/link/crypto";
import type { LinkMessage } from "@quest3hud/schema/link/messages";
import { normaliseCode, parsePairUri } from "@quest3hud/schema/link/pairUri";
import WebSocket from "ws";
import type { LinkSessionDeps, LinkSyncSession } from "../../src/link/seams.ts";
import { createLinkServer } from "../../src/link/server.ts";
import type { LinkServerOptions } from "../../src/link/server.ts";
import type { SqliteDocumentStore } from "../../src/store/documents.ts";
import type { FilePictureStore } from "../../src/store/pictures.ts";
import { PC, temporaryStores } from "../store/fixtures.ts";

export const HS = "hs_00000000000000aa";

export interface FakeSession {
  deps: LinkSessionDeps<SqliteDocumentStore, FilePictureStore>;
  calls: string[];
}

type Options = Partial<LinkServerOptions<SqliteDocumentStore, FilePictureStore>>;

export function linkFixtures() {
  const stores = temporaryStores();
  const servers: ReturnType<typeof createLinkServer>[] = [];
  const clients: WebSocket[] = [];

  return {
    async start(options: Options = {}, port = 0) {
      stores.clock.time = Date.now();
      const store = await stores.open();
      const sessions: FakeSession[] = [];
      const logs: string[] = [];
      const record = (message: string, fields?: object) =>
        void logs.push(`${message} ${JSON.stringify(fields ?? {})}`);
      const createSession = (deps: FakeSession["deps"]): LinkSyncSession => {
        const session: FakeSession = { deps, calls: [] };
        sessions.push(session);
        return {
          start: () => void session.calls.push("start"),
          receive: async (message) => {
            // Slow for pings, so that overlapping calls would show up out of order.
            if (message.type === "ping") await new Promise((resolve) => setTimeout(resolve, 5));
            session.calls.push(message.type === "ping" ? `ping ${message.sentMs}` : message.type);
          },
          dispose: () => void session.calls.push("dispose"),
        };
      };
      const server = createLinkServer({
        deviceId: PC,
        appVersion: "0.1.0",
        hostName: "Workshop PC",
        devices: store.devices,
        documents: store.documents,
        pictures: store.pictures,
        settings: store.settings,
        now: () => Date.now(),
        log: { info: record, warn: record, error: record },
        createSession,
        describer: {
          handleModels: async () => ({ status: 200, body: { data: [] } }),
          handleChatCompletions: async () => ({ status: 200, body: {} }),
        },
        listenHost: "127.0.0.1",
        listAddresses: () => ["127.0.0.1"],
        ...options,
      });
      servers.push(server);
      await server.start(port);
      return { server, store, sessions, logs, base: `http://127.0.0.1:${server.port()}` };
    },
    client(port: number, headers: Record<string, string> = {}) {
      const socket = new WebSocket(`ws://127.0.0.1:${port}/link`, { headers });
      clients.push(socket);
      return wrap(socket);
    },
    async cleanUp() {
      for (const socket of clients.splice(0)) socket.terminate();
      for (const server of servers.splice(0)) await server.stop();
      await stores.cleanUp();
    },
  };
}

function wrap(socket: WebSocket) {
  const inbox: LinkMessage[] = [];
  let wake = () => {};
  socket.on("message", (data) => {
    inbox.push(JSON.parse(data.toString()) as LinkMessage);
    wake();
  });
  socket.on("error", () => {});
  const closed = new Promise<number>((resolve) => socket.on("close", resolve));
  const opened = new Promise<void>((resolve, reject) => {
    socket.on("open", () => resolve());
    socket.on("error", reject);
  });
  opened.catch(() => {});
  return {
    socket,
    opened,
    closed,
    send: (message: unknown) =>
      socket.send(typeof message === "string" ? message : JSON.stringify(message)),
    async next(): Promise<LinkMessage> {
      while (inbox.length === 0) await new Promise<void>((resolve) => (wake = resolve));
      return inbox.shift()!;
    },
  };
}

export type Client = ReturnType<typeof wrap>;

export const hello = (mode: HandshakeMode, nonce: Uint8Array, deviceId = HS) => ({
  type: "hello" as const,
  protocolMin: 1,
  protocolMax: PROTOCOL_VERSION,
  mode,
  deviceId,
  deviceName: "Quest 3",
  appVersion: "0.1.0",
  nonce: toBase64url(nonce),
});

export type Secret =
  | { mode: "pair-qr"; uri: string }
  | { mode: "pair-code"; code: string }
  | { mode: "resume"; deviceSecret: Uint8Array };

/** The whole handshake; returns the reply to `auth` and the device secret. */
export async function shake(client: Client, secret: Secret, deviceId = HS) {
  await client.opened;
  const headsetNonce = randomNonce();
  client.send(hello(secret.mode, headsetNonce, deviceId));
  const challenge = await client.next();
  if (challenge.type !== "challenge") return { reply: challenge };
  const pcNonce = Buffer.from(challenge.nonce, "base64url");
  const codeSalt = challenge.codeSalt ? Buffer.from(challenge.codeSalt, "base64url") : undefined;

  let ikm: Uint8Array;
  if (secret.mode === "resume") ikm = secret.deviceSecret;
  else if (secret.mode === "pair-code") ikm = deriveCodeKey(normaliseCode(secret.code)!, codeSalt!);
  else {
    const parsed = parsePairUri(secret.uri);
    if (!parsed.ok) throw new Error("bad pairing URI");
    ikm = parsed.value.secret;
  }
  const transcript = buildTranscript({
    protocolMin: 1,
    protocolMax: PROTOCOL_VERSION,
    protocol: challenge.protocol,
    mode: secret.mode,
    deviceId,
    pcId: challenge.pcId,
    headsetNonce,
    pcNonce,
    codeSalt,
  });
  const proofKey = deriveProofKey(ikm, headsetNonce, pcNonce);
  client.send({ type: "auth", proof: makeProof(proofKey, "headset", transcript) });
  const reply = await client.next();
  if (reply.type === "welcome" && !verifyProof(proofKey, "pc", transcript, reply.proof)) {
    throw new Error("the PC's proof is wrong");
  }
  const deviceSecret =
    secret.mode === "resume" ? secret.deviceSecret : deriveDeviceSecret(ikm, headsetNonce, pcNonce);
  return { reply, deviceSecret };
}

/** Waits until `condition` holds. */
export async function until(condition: () => unknown, ms = 3000): Promise<void> {
  const end = Date.now() + ms;
  while (!(await condition())) {
    if (Date.now() > end) throw new Error("condition not met in time");
    await new Promise((resolve) => setTimeout(resolve, 5));
  }
}
