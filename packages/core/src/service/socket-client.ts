// The ServiceClient of a process that is not the host.
import { createConnection } from "node:net";
import type { Socket } from "node:net";
import { dirname } from "node:path";

import type { ChangeEvent, DocumentId, LinkStatus, OpEvent } from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";
import type { OpDescription } from "../ops/types.ts";
import { createListeners } from "./client.ts";
import type { InvokeOptions, ResultOf, ServiceClient } from "./client.ts";
import { isPrivateDir } from "./lock.ts";
import { abortable } from "./local.ts";
import {
  createFrameReader,
  describeValue,
  encodeFrame,
  handoverValue,
  invokeValue,
  protocolVersion,
  serverFrame,
} from "./protocol.ts";

interface Pending {
  resolve(value: unknown): void;
  reject(error: OpError): void;
  onEvent?: InvokeOptions["onEvent"];
}

export interface SocketClient extends ServiceClient {
  /** True when the host agreed and is closing. */
  requestHandover(): Promise<boolean>;
}

const gone = () => new OpError("unavailable", "The HUD service went away.");

/**
 * Connects to a host. Resolves null when none is listening there. Throws when there is one that
 * cannot be used: another protocol version, or a socket folder that is not private.
 */
export function connectSocket(socketPath: string, helloMs = 5000): Promise<SocketClient | null> {
  if (!isPrivateDir(dirname(socketPath))) return Promise.resolve(null);

  const changes = createListeners<ChangeEvent>();
  const mutations = createListeners<string>();
  const link = createListeners<LinkStatus>();
  const closes = createListeners<void>();
  const pending = new Map<number, Pending>();
  const socket: Socket = createConnection(socketPath);
  let nextId = 0;
  let open = false;
  let closing = false;
  let reason: OpError | undefined;

  const request = (frame: object, id: number, onEvent?: InvokeOptions["onEvent"]) =>
    new Promise<unknown>((resolve, reject) => {
      if (!open) return reject(gone());
      const line = encodeFrame(frame);
      if (line === null) return reject(new OpError("invalid", "The input is too large."));
      pending.set(id, { resolve, reject, onEvent });
      socket.write(line);
    });

  const client: SocketClient = {
    role: "client",
    async invoke<N extends string>(
      name: N,
      input?: unknown,
      options: InvokeOptions = {},
    ): Promise<ResultOf<N>> {
      const { onEvent, signal } = options;
      if (signal?.aborted) throw new OpError("unavailable", "Cancelled.");
      const id = nextId++;
      const reply = request({ type: "invoke", id, name, input }, id, (event) => {
        if (!signal?.aborted) onEvent?.(event);
      }).then((value) => invokeValue.parse(value) as ResultOf<N>);
      return signal ? abortable(reply, signal) : reply;
    },
    async describeOps() {
      const id = nextId++;
      const value = await request({ type: "describe", id }, id);
      return describeValue.parse(value) as unknown as OpDescription[];
    },
    onChange: changes.add,
    async requestHandover() {
      const id = nextId++;
      const value = await request({ type: "handover", id }, id);
      return handoverValue.parse(value).accepted;
    },
    onMutation: mutations.add,
    onLinkStatus: link.add,
    onClose: closes.add,
    close() {
      closing = true;
      return new Promise<void>((resolve) => {
        if (socket.closed) return resolve();
        socket.once("close", () => resolve());
        socket.destroySoon();
      });
    },
  };

  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => socket.destroy(), helloMs);
    const fail = (error: OpError) => {
      reason = error;
      socket.destroy();
    };

    const onFrame = createFrameReader(
      serverFrame,
      (frame) => {
        switch (frame.type) {
          case "hello": {
            if (frame.protocol !== protocolVersion) {
              return fail(
                new OpError(
                  "conflict",
                  `The running HUD service speaks protocol ${frame.protocol} and this program ` +
                    `speaks ${protocolVersion}. Quit the running one and try again.`,
                ),
              );
            }
            clearTimeout(timer);
            open = true;
            return resolve(client);
          }
          case "result":
          case "failure": {
            const waiting = pending.get(frame.id);
            pending.delete(frame.id);
            if (frame.type === "result") waiting?.resolve(frame.value);
            else waiting?.reject(OpError.from(frame.error));
            return;
          }
          case "event":
            try {
              pending.get(frame.id)?.onEvent?.(frame.event as OpEvent);
            } catch {
              // The caller's handler failed; the call goes on.
            }
            return;
          case "change":
            return changes.send({
              ids: frame.change.ids as DocumentId[],
              origin: frame.change.origin,
            });
          case "mutation":
            return mutations.send(frame.name);
          case "link":
            return link.send(frame.status as unknown as LinkStatus);
          case "fatal":
            return fail(OpError.from(frame.error));
        }
      },
      (message) => fail(new OpError("unavailable", `The HUD service sent bad data. ${message}`)),
    );

    socket.on("connect", () => {
      socket.write(encodeFrame({ type: "hello", protocol: protocolVersion })!);
    });
    socket.on("data", onFrame);
    // "close" follows every error.
    socket.on("error", () => {});
    socket.on("close", () => {
      clearTimeout(timer);
      const wasOpen = open;
      open = false;
      for (const waiting of pending.values()) waiting.reject(reason ?? gone());
      pending.clear();
      if (wasOpen && !closing) closes.send();
      if (wasOpen) return;
      if (reason) reject(reason);
      else resolve(null);
    });
  });
}
