// Which provider and model each job uses, as saved in the settings, and the model made from it.
import type { LanguageModel } from "ai";

import type { SettingsStore } from "../ops/context.ts";
import { AiError } from "./errors.ts";
import { providerKey } from "./keys.ts";
import type { Environment, KeySource } from "./keys.ts";
import { isProviderId, PROVIDER_IDS, providers } from "./providers.ts";
import type { ModelConfig, ProviderDefinition, ProviderId } from "./providers.ts";

export type ModelRole = "vision" | "chat";

export interface ModelChoice {
  provider: ProviderId;
  model: string;
}

export const AI_SETTINGS = {
  /** A `ModelChoice`: the active provider and model for describing scans. */
  vision: "ai.vision",
  /** A `ModelChoice`: the active provider and model for the assistant. */
  chat: "ai.chat",
  localBaseUrl: "ai.local.baseUrl",
} as const;

export interface ModelDeps {
  settings: SettingsStore;
  /** Null on a host without a key store; the environment variables are used then. */
  keys: KeySource | null;
  env?: Environment;
  /** Replaced by tests. */
  createModel?: (provider: ProviderId, config: ModelConfig) => LanguageModel;
}

export function defaultModel(provider: ProviderId, role: ModelRole): string | null {
  const definition: ProviderDefinition = providers[provider];
  return role === "vision" ? definition.defaultVisionModel : definition.defaultChatModel;
}

export async function savedChoice(
  settings: SettingsStore,
  role: ModelRole,
): Promise<ModelChoice | null> {
  const value = await settings.get<{ provider?: unknown; model?: unknown }>(AI_SETTINGS[role]);
  if (!value || !isProviderId(value.provider) || typeof value.model !== "string") return null;
  return value.model ? { provider: value.provider, model: value.model } : null;
}

/** The saved choice, else the first provider with a key and a default model. */
export async function activeChoice(
  settings: SettingsStore,
  role: ModelRole,
  hasKey: (provider: ProviderId) => Promise<boolean>,
): Promise<ModelChoice | null> {
  const saved = await savedChoice(settings, role);
  if (saved) return saved;
  for (const provider of PROVIDER_IDS) {
    const model = defaultModel(provider, role);
    if (model && (await hasKey(provider))) return { provider, model };
  }
  return null;
}

function keyFor(deps: ModelDeps, provider: ProviderId) {
  return providerKey(deps.keys, provider, providers[provider].keyVariable, deps.env);
}

export async function hasProviderKey(deps: ModelDeps, provider: ProviderId): Promise<boolean> {
  return !!(await keyFor(deps, provider));
}

/** Makes the model, or says what is missing. */
export async function buildModel(deps: ModelDeps, choice: ModelChoice): Promise<LanguageModel> {
  const definition: ProviderDefinition = providers[choice.provider];
  const key = await keyFor(deps, choice.provider);
  if (definition.needsKey && !key) {
    throw new AiError("not-configured", `No ${definition.label} key is set up on the PC.`);
  }
  let baseUrl: string | null = null;
  if (definition.needsBaseUrl) {
    baseUrl = (await deps.settings.get<string>(AI_SETTINGS.localBaseUrl)) ?? null;
    if (!baseUrl) throw new AiError("not-configured", "No local server address is set on the PC.");
  }
  const config = { key, baseUrl, model: choice.model };
  return deps.createModel
    ? deps.createModel(choice.provider, config)
    : definition.languageModel(config);
}

export async function resolveModel(deps: ModelDeps, role: ModelRole): Promise<LanguageModel> {
  const choice = await activeChoice(deps.settings, role, (p) => hasProviderKey(deps, p));
  if (!choice) throw new AiError("not-configured", "No AI provider is set up on the PC.");
  return buildModel(deps, choice);
}
