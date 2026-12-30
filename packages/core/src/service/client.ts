// The one interface the desktop app, the CLI and the MCP server use, whether they host the
// service or connect to it. No Node imports here: the renderer may see these types.
import type { ChangeEvent, LinkStatus, OpEvent } from "../ops/context.ts";
import type { InvokeResult, OpName, OpOutput } from "../ops/registry.ts";
import type { OpDescription } from "../ops/types.ts";

export interface InvokeOptions {
  /** Progress of a streaming operation, in order, all before the promise settles. */
  onEvent?(event: OpEvent): void;
  /**
   * Stops waiting and delivering events. The operation itself runs on, except a chat reply sent
   * over the socket, which the host stops, as it does for a client that disconnects.
   */
  signal?: AbortSignal;
}

export type ResultOf<N extends string> = InvokeResult<N extends OpName ? OpOutput<N> : unknown>;

export interface ServiceClient {
  /** "host" when this process owns the database and the headset link. */
  readonly role: "host" | "client";
  /** Rejects only with OpError. */
  invoke<N extends string>(name: N, input?: unknown, options?: InvokeOptions): Promise<ResultOf<N>>;
  describeOps(): Promise<OpDescription[]>;
  /** Documents changed, by any program or by the headset. */
  onChange(listener: (event: ChangeEvent) => void): () => void;
  /**
   * A changing operation succeeded for some program. Covers what is not a document (settings,
   * keys, chat threads, pairing), which `onChange` does not report.
   */
  onMutation(listener: (name: string) => void): () => void;
  onLinkStatus(listener: (status: LinkStatus) => void): () => void;
  /** The connection to the host ended, not through `close()`. Call `connectOrHost` again. */
  onClose(listener: () => void): () => void;
  /** A client disconnects. The host shuts the whole service down. */
  close(): Promise<void>;
}

/** A set of listeners. One that throws does not stop the others. */
export function createListeners<T>() {
  const set = new Set<(value: T) => void>();
  return {
    add(listener: (value: T) => void): () => void {
      set.add(listener);
      return () => void set.delete(listener);
    },
    send(value: T): void {
      for (const listener of set) {
        try {
          listener(value);
        } catch {
          // A view that fails to refresh must not break the caller.
        }
      }
    },
    clear: () => set.clear(),
  };
}
