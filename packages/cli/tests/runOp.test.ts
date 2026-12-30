import type { OpEvent } from "@quest3hud/core/ops/context";
import { OpError } from "@quest3hud/core/ops/errors";
import { createTestContext } from "@quest3hud/core/ops/testing";
import { describe, expect, it } from "vitest";

import { EXIT_CODES, reportError } from "../src/errors.ts";
import { demoOps } from "./testOps.ts";
import { fakeIo, fakeService, hud } from "./helpers.ts";

describe("errors", () => {
  it("has its own exit code for every error class", () => {
    const codes = Object.values(EXIT_CODES);
    expect(new Set(codes).size).toBe(codes.length);
    for (const [code, exit] of Object.entries(EXIT_CODES)) {
      const io = fakeIo();
      expect(reportError(io, new OpError(code as never, "why"), false)).toBe(exit);
      expect(io.err).toBe(`error (${code}): why\n`);
    }
    expect(reportError(fakeIo(), new Error("bug"), false)).toBe(1);
  });

  it("puts the error on stdout as JSON with --json", async () => {
    const result = await hud(["notes", "get", "--list-id", "nowhere", "--json"], fakeService());
    expect(result.code).toBe(EXIT_CODES.not_found);
    expect(JSON.parse(result.out).error.code).toBe("not_found");
    expect(result.err).toBe("");
  });

  it("separates a usage error from an unavailable service", async () => {
    expect((await hud(["notes", "nonsense"], fakeService())).code).toBe(2);
    expect((await hud(["notes"], fakeService())).code).toBe(2);
    const down = await hud(["timer", "get"], fakeService(), fakeIo(), {
      connect: async () => {
        throw new OpError("unavailable", "No service.");
      },
    });
    expect(down.code).toBe(6);
  });

  it("prints only the output with --json, and closes the client", async () => {
    const service = fakeService();
    const result = await hud(["notes", "create-list", "--name", "Shop", "--json"], service);
    expect(result.code).toBe(0);
    expect(JSON.parse(result.out)).toBeTypeOf("object");
    expect(result.err).toBe("");
    expect(service.closes()).toBe(1);
  });
});

describe("destructive operations", () => {
  const wipe = async (args: string[], io = fakeIo()) => {
    const service = fakeService({ ops: demoOps });
    const result = await hud(["demo", "wipe", ...args], service, io);
    return { ...result, ran: service.calls.length };
  };

  it("asks on a terminal and runs only on yes", async () => {
    const yes = await wipe([], fakeIo({ tty: true, answers: ["yes"] }));
    expect([yes.code, yes.ran]).toEqual([0, 1]);
    expect(yes.io.questions[0]).toContain("Type yes to continue");
    const no = await wipe([], fakeIo({ tty: true, answers: ["y"] }));
    expect([no.code, no.ran]).toEqual([EXIT_CODES.refused, 0]);
  });

  it("refuses without a terminal, unless --yes", async () => {
    const refused = await wipe([]);
    expect([refused.code, refused.ran]).toEqual([4, 0]);
    expect(refused.err).toContain("--yes");
    for (const args of [["--yes"], ["--yes", "--json"]]) expect((await wipe(args)).ran).toBe(1);
  });
});

describe("streaming", () => {
  const reply = { id: "m1", role: "assistant" as const, text: "Hello there", createdMs: 1 };

  async function send(args: string[], io = fakeIo()) {
    const context = createTestContext();
    const answers: boolean[] = [];
    let answered = () => {};
    context.chat.confirmTool = async (_thread, _call, allow) => {
      answers.push(allow);
      answered();
    };
    context.chat.send = async (ctx, threadId) => {
      const events: OpEvent[] = [
        { type: "chat.delta", threadId, text: "Hello " },
        { type: "chat.toolCall", threadId, toolCallId: "t", name: "notes_deleteList", input: {} },
        {
          type: "chat.confirm",
          threadId,
          toolCallId: "t",
          name: "notes_deleteList",
          input: {},
          target: 'the list "Shop" (shop)',
          fingerprint: "f",
        },
      ];
      const waiting = new Promise<void>((resolve) => (answered = resolve));
      for (const event of events) ctx.emit(event);
      await waiting;
      ctx.emit({ type: "chat.delta", threadId, text: "there" });
      return reply;
    };
    const result = await hud(
      ["chat", "send", "--thread-id", "a", "--text", "hi", ...args],
      fakeService({ context }),
      io,
    );
    return { ...result, answers };
  }

  it("prints deltas and tool calls, and asks about a confirmation", async () => {
    const result = await send([], fakeIo({ tty: true, answers: ["yes"] }));
    expect(result.code).toBe(0);
    expect(result.out).toBe("Hello \n[tool] notes_deleteList\nthere\n");
    expect(result.answers).toEqual([true]);
    expect(result.io.questions[0]).toContain('the list "Shop" (shop)');
  });

  it("refuses without a terminal or with --no-tools, and allows with --yes", async () => {
    expect((await send([])).answers).toEqual([false]);
    expect((await send(["--no-tools"], fakeIo({ tty: true }))).answers).toEqual([false]);
    expect((await send(["--yes"])).answers).toEqual([true]);
  });

  it("prints only the final output with --json", async () => {
    const result = await send(["--json", "--yes"]);
    expect(JSON.parse(result.out)).toEqual({ message: reply });
  });
});
