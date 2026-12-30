// AI providers, keys, models and scan actions.
import { safeIdSchema } from "@quest3hud/schema/documents/shared";
import { scanDescriptionSchema } from "@quest3hud/schema/documents/scan";
import type { Scan } from "@quest3hud/schema/documents/scan";
import { scanDocId } from "@quest3hud/schema/ids";
import { z } from "zod";
import { CHAT_MODEL_NAME_MAX_LENGTH } from "@quest3hud/schema/chat";

import { environmentKey } from "../ai/keys.ts";
import { activeChoice, AI_SETTINGS } from "../ai/models.ts";
import type { ModelChoice } from "../ai/models.ts";
import { cleanBaseUrl, PROVIDER_IDS, providers } from "../ai/providers.ts";
import type { ProviderDefinition, ProviderId } from "../ai/providers.ts";
import { confirmation } from "./confirmation.ts";
import { withStoreLock } from "./context.ts";
import type { DocumentId, OpContext } from "./context.ts";
import { OpError } from "./errors.ts";
import { defineOp, defineOps } from "./types.ts";

const providerField = z.enum(PROVIDER_IDS).describe("Which AI provider");
const choiceSchema = z.object({
  provider: providerField,
  model: z.string().trim().min(1).max(CHAT_MODEL_NAME_MAX_LENGTH).describe("The provider's model id"),
});
const scanIdField = safeIdSchema.describe("Id of a saved scan");
const done = z.object({ ok: z.boolean() });
const documentId = (scanId: string) => scanDocId(scanId) as DocumentId;

async function hasKey(ctx: OpContext, provider: ProviderId): Promise<boolean> {
  return (
    (await ctx.secrets.has(provider).catch(() => false)) ||
    !!environmentKey(providers[provider].keyVariable)
  );
}

async function scanExists(ctx: OpContext, scanId: string): Promise<Scan> {
  const document = await ctx.store.get<Scan>(documentId(scanId));
  if (!document) throw new OpError("not_found", "There is no saved scan with that id.");
  return document.body;
}

const listProviders = defineOp({
  name: "ai.providers",
  summary: "List the AI providers, whether each has a key, and which models are in use.",
  input: z.object({}),
  output: z.object({
    providers: z.array(
      z.object({
        id: z.string(),
        label: z.string(),
        needsKey: z.boolean(),
        hasKey: z.boolean(),
        needsBaseUrl: z.boolean(),
        baseUrl: z.string().nullable(),
        defaultVisionModel: z.string().nullable(),
        defaultChatModel: z.string().nullable(),
      }),
    ),
    vision: choiceSchema.nullable(),
    chat: choiceSchema.nullable(),
  }),
  mutates: false,
  destructive: false,
  async run(ctx) {
    const baseUrl = (await ctx.settings.get<string>(AI_SETTINGS.localBaseUrl)) ?? null;
    const list = await Promise.all(
      PROVIDER_IDS.map(async (id) => {
        const p: ProviderDefinition = providers[id];
        return {
          id,
          label: p.label,
          needsKey: p.needsKey,
          hasKey: await hasKey(ctx, id),
          needsBaseUrl: p.needsBaseUrl,
          baseUrl: p.needsBaseUrl ? baseUrl : null,
          defaultVisionModel: p.defaultVisionModel,
          defaultChatModel: p.defaultChatModel,
        };
      }),
    );
    const choice = (role: "vision" | "chat"): Promise<ModelChoice | null> =>
      activeChoice(ctx.settings, role, (id) => hasKey(ctx, id));
    return { providers: list, vision: await choice("vision"), chat: await choice("chat") };
  },
});

const setKey = defineOp({
  name: "ai.setKey",
  summary: "Store a provider's API key, or the address of a local server.",
  input: z.object({
    provider: providerField,
    key: z
      .string()
      .trim()
      .regex(/^\S+$/, "The key must not be empty or contain spaces.")
      .max(1000)
      .meta({ writeOnly: true })
      .optional()
      .describe("The API key; optional for a local server"),
    baseUrl: z
      .string()
      .max(300)
      .optional()
      .describe("Local server only: its OpenAI-compatible address, e.g. http://localhost:11434/v1"),
  }),
  output: done,
  mutates: true,
  destructive: false,
  async run(ctx, { provider, key, baseUrl }) {
    const definition: ProviderDefinition = providers[provider];
    if (baseUrl === undefined) {
      if (!key) throw new OpError("invalid", "Give the API key to store.");
      await ctx.secrets.set(provider, key);
      return { ok: true };
    }
    if (!definition.needsBaseUrl) {
      throw new OpError("invalid", `${definition.label} does not take a server address.`);
    }
    const url = cleanBaseUrl(baseUrl);
    if (!url) throw new OpError("invalid", "That server address cannot be used.");
    // A key belongs to the server it was typed for. The old key goes first, then the address, then the new key,
    // so a failure part way leaves no key rather than one paired with the wrong server.
    const previous = await ctx.settings.get<string>(AI_SETTINGS.localBaseUrl);
    const moved = url !== previous;
    if (moved && (await ctx.secrets.has(provider))) {
      if (!ctx.secrets.readOnly) await ctx.secrets.delete(provider);
      // A key from the environment cannot be removed here. Setting the first address is fine, but
      // moving to another server would send that key somewhere it was not meant for.
      else if (previous) {
        throw new OpError(
          "refused",
          "The key for the local server comes from the environment. Unset it there before changing the address.",
        );
      }
    }
    await ctx.settings.set(AI_SETTINGS.localBaseUrl, url);
    if (key) await ctx.secrets.set(provider, key);
    return { ok: true };
  },
});

const removeKey = defineOp({
  name: "ai.removeKey",
  summary: "Delete a provider's stored API key.",
  input: z.object({ provider: providerField }),
  output: done,
  mutates: true,
  destructive: true,
  // A key cannot be read back, so one replaced by another is not noticed.
  async confirm(ctx, input) {
    const { label } = providers[input.provider];
    return confirmation(`the stored API key for ${label}`, input, [
      input.provider,
      await ctx.secrets.has(input.provider),
    ]);
  },
  async run(ctx, { provider }) {
    await ctx.secrets.delete(provider);
    return { ok: true };
  },
});

const setModels = defineOp({
  name: "ai.setModels",
  summary: "Choose the provider and model for describing scans and for the assistant.",
  input: z
    .object({
      vision: choiceSchema.optional().describe("Model that looks at scan pictures"),
      chat: choiceSchema.optional().describe("Model behind the assistant"),
    })
    .refine((input) => input.vision || input.chat, "Give vision, chat or both."),
  output: done,
  mutates: true,
  destructive: false,
  async run(ctx, { vision, chat }) {
    if (vision) await ctx.settings.set(AI_SETTINGS.vision, vision);
    if (chat) await ctx.settings.set(AI_SETTINGS.chat, chat);
    return { ok: true };
  },
});

const testProvider = defineOp({
  name: "ai.testProvider",
  summary: "Send a tiny request to a provider to see whether it works.",
  input: z.object({ provider: providerField }),
  output: z.object({ ok: z.boolean(), message: z.string() }),
  mutates: false,
  destructive: false,
  slow: true,
  run: (ctx, { provider }) => ctx.ai.testProvider(provider),
});

const describeScan = defineOp({
  name: "ai.describeScan",
  summary: "Describe a saved scan's picture again, and optionally save the new description.",
  input: z.object({
    scanId: scanIdField,
    save: z.boolean().default(false).describe("Save it; otherwise it is only returned"),
  }),
  output: z.object({ description: scanDescriptionSchema, saved: z.boolean() }),
  mutates: true,
  destructive: false,
  slow: true,
  async run(ctx, { scanId, save }) {
    await scanExists(ctx, scanId);
    const description = await ctx.ai.describeScan(scanId);
    if (save) {
      await withStoreLock(ctx.store, async () => {
        // Read again: the scan may have been edited or deleted during the wait.
        const scan = await scanExists(ctx, scanId);
        await ctx.store.commit([{ id: documentId(scanId), body: { ...scan, description } }]);
      });
    }
    return { description, saved: save };
  },
});

const askScan = defineOp({
  name: "ai.askScan",
  summary: "Ask a question about a saved scan's picture.",
  input: z.object({
    scanId: scanIdField,
    question: z.string().trim().min(1).max(1000).describe("The question to answer"),
  }),
  output: z.object({ answer: z.string() }),
  mutates: false,
  destructive: false,
  slow: true,
  async run(ctx, { scanId, question }) {
    await scanExists(ctx, scanId);
    return { answer: await ctx.ai.askScan(scanId, question) };
  },
});

export const aiOps = defineOps(
  listProviders,
  setKey,
  removeKey,
  setModels,
  testProvider,
  describeScan,
  askScan,
);
