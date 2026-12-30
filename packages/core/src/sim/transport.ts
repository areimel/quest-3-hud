// The simulated headset's way onto the network: a WebSocket client and plain HTTP.
// Behind an interface so that a test can swap it.
import WebSocket from "ws";
import { protocol } from "@quest3hud/schema/contract";

export type Received =
  | { kind: "message"; text: string }
  | { kind: "closed"; code: number }
  | { kind: "timeout" };

export interface LinkSocket {
  send(text: string): void;
  /** The next message, in order of arrival. One caller at a time. */
  next(timeoutMs: number): Promise<Received>;
  close(code: number): void;
}

export interface HttpRequest {
  method: string;
  headers: Record<string, string>;
  body?: Uint8Array | string | undefined;
  timeoutMs: number;
  /** A longer reply is an error, as for the headset's capped download. */
  maxBytes: number;
}

export interface HttpReply {
  status: number;
  body: Buffer;
}

export interface Transport {
  connect(url: string, timeoutMs: number): Promise<LinkSocket>;
  request(url: string, request: HttpRequest): Promise<HttpReply>;
}

/** How long a closing handshake may take before the socket is dropped. */
const CLOSE_GRACE_MS = 500;

function wrap(socket: WebSocket): LinkSocket {
  const queue: Received[] = [];
  let closed: Received | undefined;
  let waiter: ((received: Received) => void) | undefined;
  const push = (received: Received) => {
    if (waiter) waiter(received);
    else queue.push(received);
  };
  socket.on("message", (data, isBinary) => {
    // The protocol carries text frames only; an empty text reads as a bad message.
    push({ kind: "message", text: isBinary ? "" : data.toString() });
  });
  socket.on("error", () => {}); // "close" follows and says enough
  socket.on("close", (code) => {
    closed = { kind: "closed", code };
    push(closed);
  });
  return {
    send(text) {
      if (socket.readyState === WebSocket.OPEN) socket.send(text);
    },
    next(timeoutMs) {
      const ready = queue.shift() ?? closed;
      if (ready) return Promise.resolve(ready);
      return new Promise((resolve) => {
        const timer = setTimeout(() => done({ kind: "timeout" }), timeoutMs);
        const done = (received: Received) => {
          clearTimeout(timer);
          waiter = undefined;
          resolve(received);
        };
        waiter = done;
      });
    },
    close(code) {
      if (socket.readyState === WebSocket.CLOSED) return;
      socket.close(code);
      setTimeout(() => socket.terminate(), CLOSE_GRACE_MS).unref();
    },
  };
}

export const networkTransport: Transport = {
  connect(url, timeoutMs) {
    return new Promise((resolve, reject) => {
      const socket = new WebSocket(url, {
        handshakeTimeout: timeoutMs,
        perMessageDeflate: false,
        maxPayload: protocol.maxMessageBytes,
      });
      const link = wrap(socket); // listens before "open", so no first message is missed
      socket.once("open", () => resolve(link));
      socket.once("error", () => reject(new Error("The PC could not be reached.")));
    });
  },

  async request(url, { method, headers, body, timeoutMs, maxBytes }) {
    const response = await fetch(url, {
      method,
      headers,
      body: typeof body === "string" || body === undefined ? (body ?? null) : new Uint8Array(body),
      redirect: "manual",
      signal: AbortSignal.timeout(timeoutMs),
    });
    const chunks: Uint8Array[] = [];
    let size = 0;
    for await (const chunk of response.body ?? []) {
      size += chunk.length;
      if (size > maxBytes) throw new Error("The reply was too large.");
      chunks.push(chunk);
    }
    return { status: response.status, body: Buffer.concat(chunks) };
  },
};
