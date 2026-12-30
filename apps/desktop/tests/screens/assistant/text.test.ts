import { describe, expect, it } from "vitest";
import { clockText, secondsLeft } from "../../../renderer/screens/assistant/countdown";
import { chatReadiness } from "../../../renderer/screens/assistant/readiness";
import { actionText, targetText } from "../../../renderer/screens/assistant/toolText";

describe("countdown", () => {
  it("rounds up, stops at zero and reads as minutes", () => {
    expect(secondsLeft(120_000, 500)).toBe(120);
    expect(secondsLeft(1000, 5000)).toBe(0);
    expect(clockText(65)).toBe("1:05");
  });
});

describe("tool text", () => {
  const lookups = { lists: [{ id: "l1", name: "To-do" }], profiles: [{ id: "p1", name: "Coding" }], scans: [{ id: "s1", title: "Mug" }] };
  it("names the target from the input", () => {
    expect(targetText("notes.deleteList", { listId: "l1" }, lookups)).toBe("To-do");
    expect(targetText("notes.addLine", { listId: "to-do" }, lookups)).toBe("To-do");
    expect(targetText("profiles.get", { profileId: "p1" }, lookups)).toBe("Coding");
    expect(targetText("catalog.delete", { id: "s1" }, lookups)).toBe("Mug");
    expect(targetText("pair.forget", {}, lookups)).toBeNull();
  });
  it("uses plain words, else the summary", () => {
    expect(actionText("notes.deleteList", "x")).toBe("Delete a whole note list");
    expect(actionText("timer.reset", "Reset the timer.")).toBe("Reset the timer");
    expect(actionText("new.op", undefined)).toBe("new.op");
  });
});

describe("chatReadiness", () => {
  const provider = { id: "local", label: "Local server", needsKey: false, hasKey: false, needsBaseUrl: true, baseUrl: null, defaultVisionModel: null, defaultChatModel: null };
  const chat = { provider: "local" as const, model: "m" };
  it("needs a choice, and what that provider needs", () => {
    expect(chatReadiness({ chat: null, providers: [provider] }).ready).toBe(false);
    expect(chatReadiness({ chat, providers: [provider] }).ready).toBe(false);
    expect(chatReadiness({ chat, providers: [{ ...provider, baseUrl: "http://x/v1" }] })).toEqual({ ready: true, provider: "Local server" });
  });
});
