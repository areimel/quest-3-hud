// The service inside the host process: runs operations against the context and tells listeners
// what changed. The socket server serves this same object to other processes.
import type { ChangeEvent, LinkStatus, OpContext } from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";
import type { createRegistry } from "../ops/registry.ts";
import { createListeners } from "./client.ts";
import type { InvokeOptions, ResultOf, ServiceClient } from "./client.ts";

export type Registry = Pick<ReturnType<typeof createRegistry>, "invoke" | "describeOps">;

export interface LocalSources {
  context: OpContext;
  registry: Registry;
  onLinkStatus?(listener: (status: LinkStatus) => void): () => void;
  /** Changes made other than through `invoke`, by operation name. */
  onMutation?(listener: (name: string) => void): () => void;
  close(): Promise<void>;
}

export function createLocalClient(sources: LocalSources): ServiceClient & { dispose(): void } {
  const { context, registry } = sources;
  const changes = createListeners<ChangeEvent>();
  const mutations = createListeners<string>();
  const link = createListeners<LinkStatus>();
  const known = new Set(registry.describeOps().map((op) => op.name));
  const unsubscribe = [
    context.store.onChange(changes.send),
    sources.onLinkStatus?.(link.send),
    sources.onMutation?.(mutations.send),
  ];

  return {
    role: "host",

    async invoke<N extends string>(
      name: N,
      input?: unknown,
      options: InvokeOptions = {},
    ): Promise<ResultOf<N>> {
      const { onEvent, signal } = options;
      if (signal?.aborted) throw new OpError("unavailable", "Cancelled.");
      // Only names from the registry are logged; inputs and outputs never are.
      const op = known.has(name) ? name : "unknown";
      const started = Date.now();
      let settled = false;
      const run = registry
        .invoke(
          {
            ...context,
            emit(event) {
              if (!settled && !signal?.aborted) onEvent?.(event);
            },
          },
          name,
          input,
        )
        .then(
          (result) => {
            context.log.info("Operation done", { op, ms: Date.now() - started });
            if (result.mutated) mutations.send(name);
            return result as ResultOf<N>;
          },
          (error: unknown) => {
            const failure =
              error instanceof OpError
                ? error
                : new OpError("unavailable", `${op} failed unexpectedly. See the log.`);
            context.log.warn("Operation refused", {
              op,
              ms: Date.now() - started,
              code: failure.code,
            });
            throw failure;
          },
        )
        .finally(() => {
          settled = true;
        });
      return signal ? abortable(run, signal) : run;
    },

    describeOps: async () => registry.describeOps(),
    onChange: changes.add,
    onMutation: mutations.add,
    onLinkStatus: link.add,
    onClose: () => () => {},
    close: sources.close,

    dispose() {
      for (const stop of unsubscribe) stop?.();
      changes.clear();
      mutations.clear();
      link.clear();
    },
  };
}

/** Rejects as soon as the signal aborts; `work` is left to finish. */
export function abortable<T>(work: Promise<T>, signal: AbortSignal): Promise<T> {
  return new Promise<T>((resolve, reject) => {
    const abort = () => reject(new OpError("unavailable", "Cancelled."));
    signal.addEventListener("abort", abort, { once: true });
    work.then(resolve, reject).finally(() => signal.removeEventListener("abort", abort));
    if (signal.aborted) abort();
  });
}
