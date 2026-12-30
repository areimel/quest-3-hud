// The AI providers. Adding one is one entry in `providers`.
import { createAnthropic } from "@ai-sdk/anthropic";
import { createOpenAI } from "@ai-sdk/openai";
import { createOpenAICompatible } from "@ai-sdk/openai-compatible";
import type { LanguageModel } from "ai";

export interface ModelConfig {
  key: string | null;
  /** Only used by a provider with `needsBaseUrl`. */
  baseUrl: string | null;
  model: string;
}

export interface ProviderDefinition {
  label: string;
  needsKey: boolean;
  needsBaseUrl: boolean;
  keyVariable: string | null;
  defaultVisionModel: string | null;
  defaultChatModel: string | null;
  languageModel(config: ModelConfig): LanguageModel;
}

export const providers = {
  anthropic: {
    label: "Anthropic",
    needsKey: true,
    needsBaseUrl: false,
    keyVariable: "ANTHROPIC_API_KEY",
    defaultVisionModel: "claude-haiku-5-5",
    defaultChatModel: "claude-sonnet-5-6",
    languageModel: ({ key, model }) => createAnthropic({ apiKey: key ?? "" })(model),
  },
  openai: {
    label: "OpenAI",
    needsKey: true,
    needsBaseUrl: false,
    keyVariable: "OPENAI_API_KEY",
    defaultVisionModel: "gpt-6-luna",
    defaultChatModel: "gpt-6.1-terra",
    languageModel: ({ key, model }) => createOpenAI({ apiKey: key ?? "" })(model),
  },
  local: {
    label: "Local server",
    needsKey: false,
    needsBaseUrl: true,
    keyVariable: null,
    defaultVisionModel: null,
    defaultChatModel: null,
    languageModel: ({ key, baseUrl, model }) =>
      createOpenAICompatible({
        name: "local",
        baseURL: baseUrl ?? "",
        ...(key ? { apiKey: key } : {}),
        supportsStructuredOutputs: true,
      })(model),
  },
} satisfies Record<string, ProviderDefinition>;

export type ProviderId = keyof typeof providers;

export const PROVIDER_IDS = Object.keys(providers) as [ProviderId, ...ProviderId[]];

export function isProviderId(value: unknown): value is ProviderId {
  return typeof value === "string" && Object.hasOwn(providers, value);
}

/** An OpenAI-compatible server's address, or null when unusable. A bare host gets `/v1`. */
export function cleanBaseUrl(value: string): string | null {
  const url = URL.parse(value.trim());
  if (!url || (url.protocol !== "http:" && url.protocol !== "https:")) return null;
  if (url.username || url.password || url.search || url.hash) return null;
  const path = url.pathname.replace(/\/+$/, "");
  return url.origin + (path || "/v1");
}
