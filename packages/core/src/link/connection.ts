// One WebSocket: the handshake, then every message handed on in order.
import { CLOSE_CODES } from "@quest3hud/schema/contract";
import type { ErrorCode } from "@quest3hud/schema/contract";
import { encodeLinkMessage } from "@quest3hud/schema/link/messages";
import type { LinkMessage } from "@quest3hud/schema/link/messages";
import type { RawData, WebSocket } from "ws";
import type { Logger } from "../ops/context.ts";
import { readSessionText } from "../sync/incoming.ts";
import { createHandshake, linkError } from "./handshake.ts";
import type { HandshakeDeps, HandshakeStep, Peer } from "./handshake.ts";
import { createQueue } from "./queue.ts";

/** How long the closing handshake may take before the socket is dropped. */
const CLOSE_GRACE_MS = 1000;
/** Before `welcome` the headset sends two messages; a peer far ahead of that is dropped. */
const MAX_WAITING_BEFORE_AUTH = 4;

export interface LinkConnection {
  send(message: LinkMessage): void;
  close(code: number, reason?: string): void;
  /** Sends the `error` message of a code, then closes with its close code. */
  fail(code: ErrorCode): void;
}

/** What an authenticated connection is handed to. */
export interface LinkPeerHandler {
  receive(message: LinkMessage): Promise<void>;
  closed(): void;
}

export interface ConnectionDeps extends HandshakeDeps {
  log: Logger;
  /** Saves the pairing, sends `welcome` with `sendWelcome` and takes the connection over. */
  authenticated(
    peer: Peer,
    connection: LinkConnection,
    sendWelcome: () => void,
  ): Promise<LinkPeerHandler>;
  /** The handshake is over, one way or the other. */
  settled(): void;
}

export function serveLink(socket: WebSocket, deps: ConnectionDeps): LinkConnection {
  const handshake = createHandshake(deps);
  const queue = createQueue();
  let handler: LinkPeerHandler | null = null;
  let closing = false;
  let settled = false;
  let waiting = 0;
  let timer: NodeJS.Timeout | undefined;

  const settle = () => {
    if (!settled) deps.settled();
    settled = true;
  };
  // The handshake's step limit. After `welcome` the session watches for silence itself.
  const arm = () => {
    clearTimeout(timer);
    timer = setTimeout(
      () => void queue(() => apply(handshake.timedOut())),
      handshake.timeoutMs,
    );
    timer.unref();
  };

  const send = (message: LinkMessage) => {
    if (closing || socket.readyState !== socket.OPEN) return;
    try {
      socket.send(encodeLinkMessage(message));
    } catch {
      // A message the protocol does not allow is a fault of this program.
      deps.log.error("A link message could not be sent", { type: message.type });
      fail("internal");
    }
  };
  const close = (code: number, reason = "") => {
    if (closing) return;
    closing = true;
    clearTimeout(timer);
    socket.close(code, Buffer.from(reason).subarray(0, 120));
    setTimeout(() => socket.terminate(), CLOSE_GRACE_MS).unref();
  };
  const fail = (code: ErrorCode) => {
    if (closing) return;
    const error = linkError(code);
    deps.log.warn("The link was closed with an error", { code });
    send(error.send);
    close(error.closeCode);
  };
  const connection: LinkConnection = { send, close, fail };

  async function apply(step: HandshakeStep): Promise<void> {
    if (closing) return;
    if (step.kind === "continue") {
      send(step.send);
      arm();
      return;
    }
    clearTimeout(timer);
    if (step.kind === "reject") {
      deps.log.warn("A headset was not let in", { code: step.send.code });
      if (step.delayMs) await new Promise((resolve) => setTimeout(resolve, step.delayMs));
      send(step.send);
      close(step.closeCode);
      settle();
      return;
    }
    const taken = await deps.authenticated(step.peer, connection, () => send(step.send));
    settle();
    handler = taken;
    if (socket.readyState === socket.CLOSED) handler.closed();
  }

  async function onText(text: string): Promise<void> {
    if (closing) return;
    if (!handler) return apply(await handshake.receiveText(text));
    const incoming = readSessionText(text);
    if (incoming.kind === "message") return handler.receive(incoming.message);
    if (incoming.kind === "error") fail(incoming.code);
  }

  const failed = (error: unknown) => {
    // Only the error's name: its message could quote a document.
    deps.log.error("A link message could not be handled", {
      error: error instanceof Error ? error.name : "unknown",
    });
    fail("internal");
  };

  socket.on("message", (data: RawData, isBinary: boolean) => {
    if (closing) return;
    if (!handler && waiting >= MAX_WAITING_BEFORE_AUTH) return close(CLOSE_CODES.badMessage);
    waiting++;
    // The protocol carries text frames only; an empty text reads as a bad message.
    const text = isBinary ? "" : data.toString();
    void queue(() => onText(text))
      .catch(failed)
      .finally(() => waiting--);
  });
  socket.on("error", () => {}); // "close" follows
  socket.on("close", () => {
    closing = true;
    clearTimeout(timer);
    settle();
    handler?.closed();
  });
  arm();
  return connection;
}
