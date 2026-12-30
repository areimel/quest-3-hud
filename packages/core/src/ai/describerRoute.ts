// The two describer routes (protocol 2.1 and 2.2) without a transport. The server checks the key,
// the body size and the JSON; it passes the parsed body here and sends back what comes out.
import { z } from "zod";

import type { Logger } from "../ops/context.ts";
import { describeImage } from "./describe.ts";
import { AiError, failureFields, providerError } from "./errors.ts";
import { activeChoice, hasProviderKey, resolveModel } from "./models.ts";
import type { ModelDeps } from "./models.ts";

export interface RouteReply {
  status: number;
  /** To be sent as JSON. */
  body: Record<string, unknown>;
}

export interface DescriberRoute {
  handleModels(): Promise<RouteReply>;
  /** `signal` ends the provider call, for when the headset hangs up. */
  handleChatCompletions(body: unknown, signal?: AbortSignal): Promise<RouteReply>;
}

export interface DescriberDeps extends ModelDeps {
  log: Logger;
  clock: { now(): number };
  timeoutMs?: number;
}

const DATA_URL = "data:image/jpeg;base64,";

const partSchema = z.union([
  z.object({ type: z.literal("text"), text: z.string() }),
  z.object({ type: z.literal("image_url"), image_url: z.object({ url: z.string() }) }),
]);

const requestSchema = z.object({
  model: z.string().optional(),
  messages: z.array(
    z.discriminatedUnion("role", [
      z.object({ role: z.literal("system"), content: z.string() }),
      z.object({ role: z.literal("user"), content: z.array(partSchema) }),
    ]),
  ),
  response_format: z.object({ type: z.literal("json_schema") }).optional(),
  stream: z.literal(false).optional(),
});

/** The picture and the detector's guess, or null when the body is not the headset's request. */
function readRequest(body: unknown): { jpeg: Uint8Array; hintLabel: string } | null {
  const parsed = requestSchema.safeParse(body);
  if (!parsed.success) return null;
  const users = parsed.data.messages.flatMap((m) => (m.role === "user" ? [m.content] : []));
  const [parts] = users;
  if (users.length !== 1 || !parts) return null;
  const urls = parts.flatMap((p) => (p.type === "image_url" ? [p.image_url.url] : []));
  const [url] = urls;
  if (urls.length !== 1 || !url?.startsWith(DATA_URL)) return null;
  const base64 = url.slice(DATA_URL.length);
  if (!/^[A-Za-z0-9+/]+={0,2}$/.test(base64)) return null;
  const jpeg = Buffer.from(base64, "base64");
  if (jpeg[0] !== 0xff || jpeg[1] !== 0xd8 || jpeg[2] !== 0xff) return null;
  const text = parts.flatMap((p) => (p.type === "text" ? [p.text] : [])).join(" ");
  const hintLabel = /detector guessed "([^"]{0,200})"\. Treat/.exec(text)?.[1] ?? "";
  return { jpeg, hintLabel };
}

function failed(status: number, type: string, message: string): RouteReply {
  return { status, body: { error: { message, type } } };
}

// Never 401 or 403 for the provider's sake: the headset would blame its own key.
const httpFailures = {
  "not-configured": [503, "provider-missing"],
  "key-refused": [502, "provider-failed"],
  timeout: [504, "provider-timeout"],
  failed: [502, "provider-failed"],
} as const;

export function createDescriberRoute(deps: DescriberDeps): DescriberRoute {
  return {
    async handleModels() {
      const choice = await activeChoice(deps.settings, "vision", (p) => hasProviderKey(deps, p));
      const ids = new Set(["default", ...(choice ? [choice.model] : [])]);
      const data = [...ids].map((id) => ({
        id,
        object: "model",
        created: 0,
        owned_by: "quest3-hud",
      }));
      return { status: 200, body: { object: "list", data } };
    },

    async handleChatCompletions(body, signal) {
      const request = readRequest(body);
      if (!request) return failed(400, "bad-request", "The description request was not understood.");
      try {
        const description = await describeImage({
          ...request,
          model: await resolveModel(deps, "vision"),
          ...(signal ? { abortSignal: signal } : {}),
          ...(deps.timeoutMs ? { timeoutMs: deps.timeoutMs } : {}),
        });
        return {
          status: 200,
          body: {
            id: `chatcmpl-${crypto.randomUUID().slice(0, 8)}`,
            object: "chat.completion",
            created: Math.floor(deps.clock.now() / 1000),
            model: "default",
            choices: [
              {
                index: 0,
                message: { role: "assistant", content: JSON.stringify(description) },
                finish_reason: "stop",
              },
            ],
          },
        };
      } catch (error) {
        const failure = providerError(error);
        deps.log.warn("Describing a scan failed", failureFields(failure));
        const [status, type] = httpFailures[failure instanceof AiError ? failure.failure : "failed"];
        return failed(status, type, failure.message);
      }
    },
  };
}
