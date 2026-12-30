// State behind the provider and model choices.
import type { OpOutput } from "@quest3hud/core/ops/registry";

export type Provider = OpOutput<"ai.providers">["providers"][number];
export type Task = "vision" | "chat";
export interface Choice { provider: string; model: string }

export const defaultModel = (provider: Provider | undefined, task: Task): string =>
  (task === "vision" ? provider?.defaultVisionModel : provider?.defaultChatModel) ?? "";

/**
 * What the two fields show after a provider is picked, and whether that can be saved now. A provider
 * without a default waits for a model to be typed.
 */
export function pickProvider(id: string, task: Task, providers: readonly Provider[], saved: Choice | null): { draft: Choice; save: boolean } {
  if (saved?.provider === id) return { draft: saved, save: false };
  const model = defaultModel(providers.find((p) => p.id === id), task);
  return { draft: { provider: id, model }, save: model !== "" };
}

/** A provider picked here and not yet saved wins over the stored choice. */
export const shownChoice = (saved: Choice | null, pending: Choice | null): Choice | null =>
  pending && pending.provider !== saved?.provider ? pending : saved;

/** The pick still to show once its save settled: a failed one goes, unless another was picked since. */
export const pendingAfterSave = (pending: Choice | null, sent: Choice, ok: boolean): Choice | null =>
  !ok && pending?.provider === sent.provider ? null : pending;

/** Whether the provider form holds something not saved. `address` is null while untouched. */
export const hasUnsaved = (savedUrl: string | null, address: string | null, key: string): boolean =>
  key.trim() !== "" || (address !== null && address.trim() !== (savedUrl ?? ""));

/** A field after a save: cleared, unless it was edited while the save ran. */
export const keepIfEdited = <T>(current: T, sent: T, cleared: T): T => (current === sent ? cleared : current);

/** `ai.setKey` takes no empty address, so say that rather than leave Save greyed out. */
export const addressNote = (savedUrl: string | null, address: string): string | null =>
  savedUrl && !address.trim() ? "A saved address cannot be removed. Enter a different one to replace it." : null;

/** Tells a late answer from a current one: `invalidate` makes every earlier `begin` check false. */
export function createRequestGate() {
  let generation = 0;
  return {
    invalidate(): void { generation++; },
    begin(): () => boolean {
      const started = generation;
      return () => started === generation;
    },
  };
}

/** Why this provider cannot be used yet; null when it can. */
export function missing(provider: Provider): string | null {
  if (provider.needsBaseUrl && !provider.baseUrl) return "Needs a server address.";
  if (provider.needsKey && !provider.hasKey) return "Needs an API key.";
  return null;
}

/** Mirrors `secretVariable` in core/store/secrets.ts, which the page cannot import. */
export const keyVariable = (provider: string): string => `${provider.toUpperCase().replace(/[^A-Z0-9]/g, "_")}_API_KEY`;

/** What `ai.setKey` is sent for the local server's form; null when nothing changed. */
export function localServerInput(savedUrl: string | null, address: string, key: string): { provider: "local"; baseUrl?: string; key?: string } | null {
  const url = address.trim();
  const secret = key.trim();
  const moved = url !== "" && url !== (savedUrl ?? "");
  if (!moved && !secret) return null;
  return { provider: "local", ...(moved ? { baseUrl: url } : {}), ...(secret ? { key: secret } : {}) };
}
