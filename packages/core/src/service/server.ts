// Serves the host's client to other processes over the Unix socket.
import { chmodSync } from "node:fs";
import { createServer } from "node:net";
import type { Socket } from "node:net";

import { OpError } from "../ops/errors.ts";
import type { OpErrorShape } from "../ops/errors.ts";
import type { ServiceClient } from "./client.ts";
import {
  clientFrame,
  createFrameReader,
  encodeFrame,
  maxFrameBytes,
  protocolVersion,
} from "./protocol.ts";
import type { ClientFrame, ServerFrame } from "./protocol.ts";

/** A client that stops reading is dropped rather than buffered without end. */
const maxUnsentBytes = 4 * maxFrameBytes;

/** Set on a host that lets another program take over: starts closing it. */
export type Handover = (() => void) | undefined;

function serve(
  socket: Socket,
  service: ServiceClient,
  running: Set<Promise<void>>,
  handover: Handover,
): void {
  let greeted = false;
  /** The invocations of this client still running, by request id. */
  const calls = new Map<number, AbortController>();
  const unsubscribe: (() => void)[] = [];

  const send = (frame: ServerFrame): boolean => {
    if (!socket.writable) return true;
    const line = encodeFrame(frame);
    if (line === null) return false;
    socket.write(line);
    if (socket.writableLength > maxUnsentBytes) socket.destroy();
    return true;
  };

  const drop = (error: OpErrorShape) => {
    send({ type: "fatal", error });
    socket.end();
    // Keep reading so the peer gets the reason, but not for ever.
    setTimeout(() => socket.destroy(), 500).unref();
  };

  /**
   * The signal ends the wait for any operation. A chat reply also has to be told to stop, or it
   * runs on with nobody to read it and the thread stays busy.
   */
  const track = (id: number, name: string, input: unknown): AbortSignal => {
    const abort = new AbortController();
    calls.set(id, abort);
    const { threadId } = (input ?? {}) as { threadId?: unknown };
    if (name === "chat.send" && typeof threadId === "string") {
      abort.signal.addEventListener("abort", () => {
        service.invoke("chat.stop", { threadId }).catch(() => {});
      });
    }
    return abort.signal;
  };

  const answer = async (frame: Extract<ClientFrame, { type: "invoke" | "describe" }>) => {
    const { id } = frame;
    try {
      const value =
        frame.type === "describe"
          ? await service.describeOps()
          : await service.invoke(frame.name, frame.input, {
              onEvent: (event) => void send({ type: "event", id, event }),
              signal: track(id, frame.name, frame.input),
            });
      if (!send({ type: "result", id, ok: true, value })) {
        send({
          type: "failure",
          id,
          error: { code: "unavailable", message: "The result is too large to send." },
        });
      }
    } catch (error) {
      const shape =
        error instanceof OpError
          ? error.toShape()
          : { code: "unavailable" as const, message: "The request failed unexpectedly." };
      send({ type: "failure", id, error: shape });
    } finally {
      // A describe has no controller, and must not take the one of an invoke with its id.
      if (frame.type === "invoke") calls.delete(id);
    }
  };

  const onFrame = (frame: ClientFrame) => {
    if (frame.type === "hello") {
      send({ type: "hello", protocol: protocolVersion, cancel: true });
      // The client reads the version from the hello and words the error itself.
      if (frame.protocol !== protocolVersion) return void socket.end();
      if (greeted) return;
      greeted = true;
      unsubscribe.push(
        service.onChange((change) => void send({ type: "change", change })),
        service.onMutation((name) => void send({ type: "mutation", name })),
        service.onLinkStatus((status) => void send({ type: "link", status: { ...status } })),
      );
      return;
    }
    if (!greeted) return drop({ code: "invalid", message: "Say hello first." });
    if (frame.type === "cancel") return calls.get(frame.id)?.abort();
    if (frame.type === "handover") {
      send({ type: "result", id: frame.id, ok: true, value: { accepted: !!handover } });
      // At once, so that the sender does not connect to this host again.
      return handover?.();
    }
    const work = answer(frame);
    running.add(work);
    void work.finally(() => running.delete(work));
  };

  socket.on(
    "data",
    createFrameReader(clientFrame, onFrame, (message) => drop({ code: "invalid", message })),
  );
  // Without a listener, one broken connection would take the host down.
  socket.on("error", () => socket.destroy());
  socket.on("close", () => {
    for (const stop of unsubscribe) stop();
    for (const call of calls.values()) call.abort();
  });
}

export async function listen(socketPath: string, service: ServiceClient, handover?: Handover) {
  const sockets = new Set<Socket>();
  const running = new Set<Promise<void>>();
  const server = createServer((socket) => {
    sockets.add(socket);
    socket.on("close", () => sockets.delete(socket));
    serve(socket, service, running, handover);
  });
  await new Promise<void>((resolve, reject) => {
    server.once("error", reject);
    server.listen(socketPath, () => {
      server.off("error", reject);
      resolve();
    });
  });
  server.on("error", () => {});
  // The private folder already keeps others out in the moment before this.
  try {
    chmodSync(socketPath, 0o600);
  } catch (error) {
    // The caller gets no handle to close it with.
    const closed = new Promise((resolve) => server.close(resolve));
    for (const socket of sockets) socket.destroy();
    await closed;
    throw error;
  }

  return {
    /** Takes no new connections, waits a while for running calls, then hangs up. */
    async close(graceMs: number): Promise<void> {
      // Closing also removes the socket file.
      const closed = new Promise<void>((resolve) => server.close(() => resolve()));
      let timer: NodeJS.Timeout | undefined;
      await Promise.race([
        Promise.allSettled([...running]),
        new Promise((resolve) => (timer = setTimeout(resolve, graceMs))),
      ]);
      clearTimeout(timer);
      for (const socket of sockets) socket.destroySoon();
      const force = setTimeout(() => sockets.forEach((socket) => socket.destroy()), 500);
      await closed;
      clearTimeout(force);
    },
  };
}
