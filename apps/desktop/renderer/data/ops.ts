// How screens read and change data: everything goes through the companion service's operations.
import { useCallback, useRef, useState, useSyncExternalStore } from "react";
import { toast } from "sonner";
import type { DocumentKind, OpEvent } from "@quest3hud/core/ops/context";
import { OpError } from "@quest3hud/core/ops/errors";
import type { OpInput, OpName, OpOutput } from "@quest3hud/core/ops/registry";
import { useAppEvent } from "../hooks/useAppEvent";
import { EMPTY, changedTags, createQueryStore, defaultTags, mutatedTags, queryKey } from "./queryStore";

export interface CallOptions {
  /** Progress of a streaming operation (`chat.send`). */
  onEvent?(event: OpEvent): void;
}

/** The input may be left out when the operation needs none. */
type Args<N extends OpName, Input, Rest extends unknown[]> =
  Record<never, never> extends OpInput<N> ? [input?: Input, ...rest: Rest] : [input: Input, ...rest: Rest];

async function call(name: string, input: unknown, options?: CallOptions): Promise<unknown> {
  const callId = crypto.randomUUID();
  const stop = options?.onEvent && window.app.on("ops:event", (e) => { if (e.callId === callId) options.onEvent?.(e.event); });
  try {
    const reply = await window.app.invoke("ops:invoke", name, input ?? {}, callId);
    if (!reply.ok) throw OpError.from(reply.error);
    return reply.output;
  } catch (error) {
    throw error instanceof OpError ? error : new OpError("unavailable", "The app could not run that.");
  } finally {
    stop?.();
  }
}

/** Runs one operation. Rejects with `OpError` (`code`, `message`). */
export function invokeOp<N extends OpName>(name: N, ...[input, options]: Args<N, OpInput<N>, [options?: CallOptions]>): Promise<OpOutput<N>> {
  return call(name, input, options) as Promise<OpOutput<N>>;
}

const store = createQueryStore(call);
let listening = false;

/** Once, on the first query: what makes queries stale. */
function listen(): void {
  if (listening) return;
  listening = true;
  window.app.on("ops:changed", (e) => store.invalidate(changedTags(e.ids)));
  window.app.on("ops:mutated", (e) => store.invalidate(mutatedTags(e.name)));
  window.app.on("ops:link-status", () => store.invalidate(["link"]));
  window.app.on("ops:service", (s) => { if (s.state === "ready") store.invalidateAll(); });
}

/** A document kind, or an operation group (the part before the dot). */
export type Tag = DocumentKind | OpName extends infer T ? (T extends `${infer G}.${string}` ? G : T) : never;

export interface UseOpOptions {
  /** Replaces the default (the operation's own group and its documents). */
  invalidatedBy?: readonly Tag[];
  /** Show the last answer while a new input loads, for search boxes and paging. */
  keepPrevious?: boolean;
}

export interface OpQuery<N extends OpName> {
  data: OpOutput<N> | undefined;
  error: OpError | null;
  /** True only while there is nothing to show yet; a refetch keeps `data`. */
  loading: boolean;
  refresh(): void;
}

/** Reads an operation and keeps it current. A null input means "not yet": nothing is fetched. */
export function useOp<N extends OpName>(name: N, ...[input, options]: Args<N, OpInput<N> | null, [options?: UseOpOptions]>): OpQuery<N> {
  const key = input === null ? null : queryKey(name, input);
  const tags = options?.invalidatedBy ?? defaultTags(name);
  const tagText = tags.join();
  const subscribe = useCallback((changed: () => void) => {
    if (key === null) return () => {};
    listen();
    return store.subscribe(key, { name, input, tags }, changed);
    // `key` stands for name and input, `tagText` for tags.
  }, [key, tagText]);
  const snapshot = useSyncExternalStore(subscribe, () => (key === null ? EMPTY : store.read(key)));
  const refresh = useCallback(() => { if (key !== null) store.refresh(key); }, [key]);

  const previous = useRef<{ name: N; data: unknown } | null>(null);
  if (snapshot.data !== undefined) previous.current = { name, data: snapshot.data };
  const kept = options?.keepPrevious && previous.current?.name === name ? previous.current.data : undefined;
  const data = (key === null ? undefined : snapshot.data ?? kept) as OpOutput<N> | undefined;
  return { data, error: snapshot.error, loading: key !== null && snapshot.fetching && data === undefined, refresh };
}

export interface Mutation<N extends OpName> {
  /** Never rejects: resolves undefined when the operation failed (the message is in `error`). */
  run(...args: Args<N, OpInput<N>, [options?: CallOptions]>): Promise<OpOutput<N> | undefined>;
  pending: boolean;
  error: OpError | null;
}

/** An operation that changes something. A failure is shown in a toast unless `silent`. */
export function useMutation<N extends OpName>(name: N, { silent = false } = {}): Mutation<N> {
  const [running, setRunning] = useState(0);
  const [error, setError] = useState<OpError | null>(null);
  const run = useCallback(async (...[input, options]: [input?: unknown, options?: CallOptions]) => {
    setRunning((n) => n + 1);
    setError(null);
    try {
      return (await call(name, input, options)) as OpOutput<N>;
    } catch (e) {
      const failure = e as OpError;   // `call` rejects with nothing else
      setError(failure);
      if (!silent) toast.error(failure.message, { id: failure.message });
      return undefined;
    } finally {
      setRunning((n) => n - 1);
    }
  }, [name, silent]) as Mutation<N>["run"];
  return { run, pending: running > 0, error };
}

/** Streamed events of this window's calls; give `callId` to hear one call only. */
export function useOpEvents(onEvent: (event: OpEvent, callId: string) => void, callId?: string): void {
  useAppEvent("ops:event", (e) => { if (callId === undefined || e.callId === callId) onEvent(e.event, e.callId); });
}
