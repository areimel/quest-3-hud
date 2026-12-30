// Whether the assistant has a provider it can use.
import type { OpOutput } from "@quest3hud/core/ops/registry";

export type Readiness = { ready: true; provider: string } | { ready: false; reason: string };

export function chatReadiness({ chat, providers }: Pick<OpOutput<"ai.providers">, "chat" | "providers">): Readiness {
  const provider = chat && providers.find((p) => p.id === chat.provider);
  if (!provider) return { ready: false, reason: "No AI provider is set up yet." };
  if (provider.needsKey && !provider.hasKey) return { ready: false, reason: `The assistant uses ${provider.label}, which has no API key.` };
  if (provider.needsBaseUrl && !provider.baseUrl) return { ready: false, reason: `The assistant uses the ${provider.label.toLowerCase()}, which has no address.` };
  return { ready: true, provider: provider.label };
}
