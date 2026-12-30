// The headset's Scan server, served by the PC.
import { MockLanguageModelV4 } from "ai/test";
import { afterEach, beforeEach, describe, expect, it } from "vitest";

import { BLUE_JPEG } from "../../src/sim/fixtures.ts";
import { createRig, pair } from "./fixtures.ts";
import type { Rig } from "./fixtures.ts";

let rig: Rig;
beforeEach(() => {
  rig = createRig();
});
afterEach(() => rig.cleanUp());

const description = {
  name: "Mug",
  category: "Kitchenware",
  summary: "A blue mug.",
  details: ["Ceramic"],
};

const model = new MockLanguageModelV4({
  doGenerate: {
    content: [{ type: "text", text: JSON.stringify(description) }],
    finishReason: { unified: "stop", raw: undefined },
    usage: {
      inputTokens: { total: 1, noCache: 1, cacheRead: 0, cacheWrite: 0 },
      outputTokens: { total: 1, text: 1, reasoning: 0 },
    },
    warnings: [],
  },
});

describe("the describer", () => {
  it("describes a picture and passes the headset's test", async () => {
    const pc = await rig.pc({ env: { ANTHROPIC_API_KEY: "test-key" }, createModel: () => model });
    const headset = rig.headset();
    await pair(pc, headset);
    expect(await headset.describe(BLUE_JPEG, "mug")).toEqual({
      ok: true,
      status: 200,
      description,
    });
    expect(await headset.testServer()).toMatchObject({ ok: true, status: 200 });
  });

  it("says when no provider is set up", async () => {
    const pc = await rig.pc();
    const headset = rig.headset();
    await pair(pc, headset);
    expect(await headset.describe(BLUE_JPEG, "mug")).toEqual({
      ok: false,
      status: 503,
      error: "No AI provider is set up on the PC.",
    });
    const reply = await fetch(`${headset.describerSettings().serverUrl}/v1/chat/completions`, {
      method: "POST",
      headers: { authorization: `Bearer ${headset.describerSettings().apiKey}` },
      body: JSON.stringify({
        messages: [
          {
            role: "user",
            content: [
              {
                type: "image_url",
                image_url: { url: `data:image/jpeg;base64,${BLUE_JPEG.toString("base64")}` },
              },
            ],
          },
        ],
      }),
    });
    expect(await reply.json()).toMatchObject({ error: { type: "provider-missing" } });
  });
});
