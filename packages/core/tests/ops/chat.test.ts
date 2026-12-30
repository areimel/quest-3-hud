import { describe, expect, it } from "vitest";

import { createMemoryChatPersistence } from "../../src/ai/chatPersistence.ts";
import { createChatControl } from "../../src/ai/chat.ts";
import { withStoreLock } from "../../src/ops/context.ts";
import { describeOps, invoke } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";

function context() {
  const ctx = createTestContext();
  ctx.chat = createChatControl({
    persistence: createMemoryChatPersistence(),
    settings: ctx.settings,
    keys: null,
    env: {},
  });
  return ctx;
}

describe("chat operations", () => {
  it("creates, lists, reads and deletes threads", async () => {
    const ctx = context();
    const { thread } = (await invoke(ctx, "chat.create", { title: "Bench" })).output;
    expect((await invoke(ctx, "chat.threads")).output.threads).toEqual([thread]);
    expect((await invoke(ctx, "chat.get", { threadId: thread.id })).output.messages).toEqual([]);
    await invoke(ctx, "chat.delete", { threadId: thread.id });
    expect((await invoke(ctx, "chat.threads")).output.threads).toEqual([]);
  });

  it("answers and stops a reply without waiting for the store lock", async () => {
    const ctx = context();
    let release = () => {};
    const held = withStoreLock(ctx.store, () => new Promise<void>((resolve) => (release = resolve)));
    await invoke(ctx, "chat.stop", { threadId: "none" });
    await expect(
      invoke(ctx, "chat.confirmTool", { threadId: "none", toolCallId: "1", allow: true }),
    ).rejects.toMatchObject({ code: "not_found" });
    release();
    await held;
  });

  it("marks sending as streaming and deleting as destructive", () => {
    const byName = new Map(describeOps().map((op) => [op.name, op]));
    expect(byName.get("chat.send")?.streams).toBe(true);
    expect(byName.get("chat.delete")?.destructive).toBe(true);
  });
});
