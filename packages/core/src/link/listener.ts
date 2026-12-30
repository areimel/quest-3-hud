// One HTTP server on one port with the WebSockets upgraded from it, and what surrounds it: why a
// port could not be had, trying it again, and how much one message may hold.
import { createServer } from "node:http";
import type { IncomingMessage, ServerResponse } from "node:http";
import type { AddressInfo } from "node:net";
import type { Duplex } from "node:stream";
import { CLOSE_CODES, protocol } from "@quest3hud/schema/contract";
import type { WebSocket } from "ws";
import type { Logger } from "../ops/context.ts";
import { isAllowedRemote, sendError } from "./http.ts";

const MAX_CONNECTIONS = 64;
/** How long the closing handshakes may take before the sockets are dropped. */
const CLOSE_GRACE_MS = 500;

// Both are above the protocol's limits, so that a long message gets `too-large` rather than a bare
// close. Before `welcome` the peer is a stranger, who may make the PC hold very little.
export const PAYLOAD_BEFORE_AUTH = 2 * protocol.maxMessageBytesBeforeAuth;
const PAYLOAD_AFTER_AUTH = 2 * protocol.maxMessageBytes;

/**
 * `ws` takes one limit for all of a server's sockets and has no call to change it, so this writes
 * the one its receiver checks at every frame. A test fails if a new version moves it.
 */
export function allowFullMessages(webSocket: WebSocket): void {
  const { _receiver: receiver } = webSocket as unknown as { _receiver?: { _maxPayload: number } };
  if (receiver) receiver._maxPayload = PAYLOAD_AFTER_AUTH;
}

export function listenProblem(error: unknown, port: number): string {
  const { code } = error as NodeJS.ErrnoException;
  if (code === "EADDRINUSE") return `Port ${port} is in use by another program.`;
  if (code === "EACCES") return `This computer does not allow the app to use port ${port}.`;
  return `The app could not listen on port ${port}.`;
}

export interface RetryDelays {
  first: number;
  max: number;
}

/** Runs `attempt` later, waiting twice as long each time until `cancel`. Never holds the program up. */
export function createRetry(attempt: () => void, delays: RetryDelays = { first: 1000, max: 30_000 }) {
  let timer: NodeJS.Timeout | undefined;
  let delay = delays.first;
  return {
    schedule(): void {
      clearTimeout(timer);
      timer = setTimeout(attempt, delay);
      timer.unref();
      delay = Math.min(delay * 2, delays.max);
    },
    cancel(): void {
      clearTimeout(timer);
      delay = delays.first;
    },
  };
}

export interface ListenerOptions {
  host: string;
  port: number;
  route(request: IncomingMessage, response: ServerResponse): Promise<void>;
  /** `adopt` hands the listener a WebSocket to close along with itself. */
  upgrade(
    request: IncomingMessage,
    socket: Duplex,
    head: Buffer,
    adopt: (webSocket: WebSocket) => void,
  ): void;
  log: Logger;
}

export interface Listener {
  /** The port listened on, also after `close`. */
  readonly port: number;
  close(): Promise<void>;
}

/** Rejects with the system's error if the port cannot be had. */
export function openListener(options: ListenerOptions): Promise<Listener> {
  const { log } = options;
  const webSockets = new Set<WebSocket>();
  const adopt = (webSocket: WebSocket) => {
    webSockets.add(webSocket);
    webSocket.once("close", () => webSockets.delete(webSocket));
  };

  const server = createServer({ maxHeaderSize: 8192 }, (request, response) => {
    options.route(request, response).catch((error: unknown) => {
      log.error("A request from the network failed", {
        error: error instanceof Error ? error.name : "unknown",
      });
      sendError(response, 500, "internal", "Something went wrong on the PC.");
    });
  });
  server.maxConnections = MAX_CONNECTIONS;
  server.headersTimeout = 10_000;
  server.requestTimeout = 30_000;
  server.on("connection", (socket) => {
    if (!isAllowedRemote(socket.remoteAddress)) socket.destroy();
  });
  server.on("upgrade", (request, socket, head) => options.upgrade(request, socket, head, adopt));

  async function close(): Promise<void> {
    for (const webSocket of webSockets) webSocket.close(CLOSE_CODES.normal);
    const done = new Promise<void>((resolve) => server.close(() => resolve()));
    server.closeAllConnections();
    // An upgraded socket is no longer the HTTP server's to close.
    const drop = setTimeout(() => {
      for (const webSocket of webSockets) webSocket.terminate();
    }, CLOSE_GRACE_MS);
    await done;
    clearTimeout(drop);
  }

  return new Promise((resolve, reject) => {
    server.once("error", reject);
    server.listen(options.port, options.host, () => {
      server.removeAllListeners("error");
      server.on("error", () => log.warn("The link server reported an error"));
      resolve({ port: (server.address() as AddressInfo).port, close });
    });
  });
}
