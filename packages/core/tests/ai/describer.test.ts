import { limits } from "@quest3hud/schema/contract";
import { APICallError } from "ai";
import { MockLanguageModelV4 } from "ai/test";
import { afterEach, describe, expect, it, vi } from "vitest";

import { describeImage } from "../../src/ai/describe.ts";
import { createDescriberRoute } from "../../src/ai/describerRoute.ts";
import type { ModelConfig, ProviderId } from "../../src/ai/providers.ts";
import { createTestContext } from "../../src/ops/testing.ts";

const KEY = "sk-test-do-not-leak-123";
const JPEG = new Uint8Array([0xff, 0xd8, 0xff, 0xe0, 0x00, 0x10, 0xff, 0xd9]);

const reply = {
  name: `Scissors ${"x".repeat(100)}`,
  category: "Hand\ntool",
  summary: "General-purpose scissors.",
  details: ["Steel blades", "  ", ...Array.from({ length: 9 }, (_, i) => `Line ${i}`)],
};

const usage = {
  inputTokens: { total: 1, noCache: 1, cacheRead: 0, cacheWrite: 0 },
  outputTokens: { total: 1, text: 1, reasoning: 0 },
};

function answering(text: string) {
  return new MockLanguageModelV4({
    doGenerate: {
      content: [{ type: "text", text }],
      finishReason: { unified: "stop", raw: undefined },
      usage,
      warnings: [],
    },
  });
}

function failing(error: unknown) {
  return new MockLanguageModelV4({
    doGenerate: async () => {
      throw error;
    },
  });
}

const apiError = (statusCode: number) =>
  new APICallError({
    message: `rejected ${KEY}`,
    url: "https://provider.example",
    requestBodyValues: { key: KEY },
    statusCode,
    responseBody: KEY,
    isRetryable: false,
  });

/** Exactly what DescriberApi.BuildRequest sends. */
function headsetRequest(label: string) {
  const schemaText = { type: "string" };
  let question = "Identify the main object in this photo.";
  if (label) {
    question += ` The on-device detector guessed "${label}". Treat that as a hint which may be wrong.`;
  }
  return JSON.parse(
    JSON.stringify({
      model: "default",
      messages: [
        {
          role: "system",
          content:
            "You identify the main object in a photo for a heads-up display. " +
            "Reply only with JSON holding name, category, summary and details.",
        },
        {
          role: "user",
          content: [
            {
              type: "image_url",
              image_url: { url: `data:image/jpeg;base64,${Buffer.from(JPEG).toString("base64")}` },
            },
            { type: "text", text: question },
          ],
        },
      ],
      response_format: {
        type: "json_schema",
        json_schema: {
          name: "scan_description",
          strict: true,
          schema: {
            type: "object",
            properties: {
              name: schemaText,
              category: schemaText,
              summary: schemaText,
              details: { type: "array", items: schemaText },
            },
            required: ["name", "category", "summary", "details"],
            additionalProperties: false,
          },
        },
      },
      max_tokens: 400,
      temperature: 0.2,
      stream: false,
    }),
  ) as unknown;
}

function setup(model: MockLanguageModelV4, options: { key?: string | null; timeoutMs?: number } = {}) {
  const ctx = createTestContext();
  const configs: [ProviderId, ModelConfig][] = [];
  const key = options.key === undefined ? KEY : options.key;
  const route = createDescriberRoute({
    settings: ctx.settings,
    keys: { reveal: async (name) => (name === "anthropic" ? key : null) },
    env: {},
    log: ctx.log,
    clock: ctx.clock,
    ...(options.timeoutMs ? { timeoutMs: options.timeoutMs } : {}),
    createModel: (provider, config) => {
      configs.push([provider, config]);
      return model;
    },
  });
  return { ctx, route, configs };
}

afterEach(() => void vi.restoreAllMocks());

describe("describeImage", () => {
  it("returns a cleaned description and sends the picture and hint", async () => {
    const model = answering(JSON.stringify(reply));
    const result = await describeImage({ jpeg: JPEG, hintLabel: "scissors", model });
    const { maxNameLength, maxDetails } = limits.scanDescription;
    expect(result.name).toHaveLength(maxNameLength);
    expect(result.category).toBe("Hand tool");
    expect(result.details).toHaveLength(maxDetails);
    expect(result.details).not.toContain("");
    const prompt = JSON.stringify(model.doGenerateCalls[0]?.prompt);
    expect(prompt).toContain("image/jpeg");
    expect(prompt).toContain('guessed \\"scissors\\"');
  });

  it("refuses an empty description", async () => {
    const empty = { name: "", category: "", summary: " ", details: [] };
    await expect(
      describeImage({ jpeg: JPEG, model: answering(JSON.stringify(empty)) }),
    ).rejects.toMatchObject({ code: "unavailable" });
  });
});

describe("describer route", () => {
  it("answers the headset's request with a reply it can parse", async () => {
    const { route, configs, ctx } = setup(answering(JSON.stringify(reply)));
    const response = await route.handleChatCompletions(headsetRequest("scissors"));

    expect(response.status).toBe(200);
    expect(response.body).not.toHaveProperty("error");
    expect(response.body).not.toHaveProperty("detail");
    const [choice] = response.body["choices"] as {
      finish_reason: string;
      message: { content: string };
    }[];
    expect(choice?.finish_reason).toBe("stop");
    const content = choice?.message.content ?? "";
    const parsed = JSON.parse(content.slice(content.indexOf("{"), content.lastIndexOf("}") + 1));
    expect(parsed.name.length).toBeLessThanOrEqual(limits.scanDescription.maxNameLength);
    expect(response.body["created"]).toBe(Math.floor(ctx.time / 1000));
    expect(configs[0]).toEqual([
      "anthropic",
      { key: KEY, baseUrl: null, model: "claude-haiku-5-5" },
    ]);
  });

  it("lists default first, then the vision model", async () => {
    const { route, ctx } = setup(answering("{}"));
    const ids = async () =>
      ((await route.handleModels()).body["data"] as { id: string }[]).map((m) => m.id);
    expect(await ids()).toEqual(["default", "claude-haiku-5-5"]);
    await ctx.settings.set("ai.vision", { provider: "openai", model: "some-model" });
    expect(await ids()).toEqual(["default", "some-model"]);
  });

  it("lists default when nothing is set up", async () => {
    const { route } = setup(answering("{}"), { key: null });
    expect((await route.handleModels()).body["data"]).toMatchObject([{ id: "default" }]);
  });

  it.each([
    ["nonsense", null],
    ["a streamed request", { ...(headsetRequest("") as object), stream: true }],
    ["no picture", { messages: [{ role: "user", content: [{ type: "text", text: "hi" }] }] }],
    [
      "not a JPEG",
      {
        messages: [
          {
            role: "user",
            content: [{ type: "image_url", image_url: { url: "data:image/jpeg;base64,aGk=" } }],
          },
        ],
      },
    ],
  ])("answers 400 to %s", async (_, body) => {
    const { route } = setup(answering("{}"));
    expect((await route.handleChatCompletions(body)).status).toBe(400);
  });

  it.each([
    ["no key", { key: null }, answering("{}"), 503, "provider-missing"],
    ["a refused key", {}, failing(apiError(401)), 502, "provider-failed"],
    ["a provider error", {}, failing(apiError(500)), 502, "provider-failed"],
    ["an unusable reply", {}, answering("I cannot"), 502, "provider-failed"],
    [
      "a timeout",
      { timeoutMs: 20 },
      new MockLanguageModelV4({
        doGenerate: ({ abortSignal }) =>
          new Promise((_, reject) =>
            abortSignal?.addEventListener("abort", () => reject(abortSignal.reason)),
          ),
      }),
      504,
      "provider-timeout",
    ],
  ] as const)("maps %s to a short error", async (_, options, model, status, type) => {
    const printed = [
      vi.spyOn(console, "error"),
      vi.spyOn(console, "warn"),
      vi.spyOn(console, "log"),
    ];
    const { route, ctx } = setup(model, options);
    const response = await route.handleChatCompletions(headsetRequest(""));

    expect(response.status).toBe(status);
    const error = response.body["error"] as { message: string; type: string };
    expect(error.type).toBe(type);
    expect(error.message.length).toBeLessThan(100);
    expect(JSON.stringify([response, ctx.logs])).not.toContain(KEY);
    for (const spy of printed) expect(spy).not.toHaveBeenCalled();
  });
});
