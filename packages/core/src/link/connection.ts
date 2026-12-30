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
import { BACKLOG_LIMITS, createBacklog, createQueue } from "./queue.ts";
import type { BacklogLimits } from "./queue.ts";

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
  /** For the tests. */
  limits?: BacklogLimits;
}

export function serveLink(socket: WebSocket, deps: ConnectionDeps): LinkConnection {
  const handshake = createHandshake(deps);
  const queue = createQueue();
  const limits = deps.limits ?? BACKLOG_LIMITS;
  const backlog = createBacklog(limits);
  let handler: LinkPeerHandler | null = null;
  let closing = false;
  let settled = false;
  let paused = false;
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
    // A peer that does not read would let what we send pile up without end.
    if (socket.bufferedAmount > limits.maxOutboundBytes) {
      deps.log.warn("The link was closed, the headset was not reading");
      return close(CLOSE_CODES.internal);
    }
    try {
      socket.send(encodeLinkMessage(message));
    } catch {
      // A message the protocol does not allow is a fault of this program.
      deps.log.error("A link message could not be sent", { type: message.type });
      fail("internal");
    }
  };
  const flow = (stop: boolean) => {
    if (paused === stop) return;
    paused = stop;
    if (stop) socket.pause();
    else socket.resume();
  };
  const close = (code: number, reason = "") => {
    if (closing) return;
    closing = true;
    clearTimeout(timer);
    socket.close(code, Buffer.from(reason).subarray(0, 120));
    flow(false); // the peer's closing frame has to be read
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
      if (socket.readyState !== socket.OPEN) return;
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
    // A close of our own that the socket has already reported; a peer's is queued behind this.
    if (closing && socket.readyState === socket.CLOSED) handler.closed();
  }

  // `closing` is our own close only: what a peer sent before it closed is still handled, so that
  // an `unpair` is not lost behind slower work (3.5). Without a handshake there is nothing to keep.
  async function onText(text: string): Promise<void> {
    if (closing) return;
    if (!handler) {
      if (socket.readyState === socket.CLOSED) return;
      return apply(await handshake.receiveText(text));
    }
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
    if (!handler && backlog.messages >= MAX_WAITING_BEFORE_AUTH) {
      return close(CLOSE_CODES.badMessage);
    }
    // The protocol carries text frames only; an empty text reads as a bad message.
    const text = isBinary ? "" : data.toString();
    const size = Buffer.byteLength(text);
    backlog.add(size);
    if (backlog.over) return fail("too-large");
    if (backlog.high) flow(true);
    void queue(() => onText(text))
      .catch(failed)
      .finally(() => {
        backlog.done(size);
        if (backlog.drained) flow(false);
      });
  });
  socket.on("error", () => {}); // "close" follows
  socket.on("close", () => {
    clearTimeout(timer);
    settle();
    if (closing) handler?.closed();
    // The peer closed: the handler is told once what it sent has been handled.
    else void queue(() => handler?.closed()).catch(failed);
  });
  arm();
  return connection;
}
