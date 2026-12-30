import { describe, expect, it } from "vitest";
import {
  addressNote, createRequestGate, hasUnsaved, keepIfEdited, keyVariable, localServerInput, missing, pendingAfterSave, pickProvider, shownChoice,
} from "../../../renderer/screens/settings/aiModel";

const base = { needsKey: true, hasKey: false, needsBaseUrl: false, baseUrl: null };
const providers = [
  { ...base, id: "anthropic", label: "Anthropic", defaultVisionModel: "v", defaultChatModel: "c" },
  { ...base, id: "local", label: "Local server", needsKey: false, needsBaseUrl: true, defaultVisionModel: null, defaultChatModel: null },
];

describe("model choice", () => {
  it("saves a provider with a default model at once", () => {
    expect(pickProvider("anthropic", "vision", providers, null)).toEqual({ draft: { provider: "anthropic", model: "v" }, save: true });
  });
  it("waits for a model when there is no default", () => {
    expect(pickProvider("local", "chat", providers, null)).toEqual({ draft: { provider: "local", model: "" }, save: false });
  });
  it("returns to the saved model and shows the pending one until saved", () => {
    const saved = { provider: "anthropic", model: "mine" };
    expect(pickProvider("anthropic", "chat", providers, saved)).toEqual({ draft: saved, save: false });
    const pending = { provider: "local", model: "" };
    expect(shownChoice(saved, pending)).toBe(pending);
    expect(shownChoice({ provider: "local", model: "m" }, pending)).toEqual({ provider: "local", model: "m" });
  });
  it("says what a provider lacks and names its variable", () => {
    expect(missing(providers[0]!)).toBe("Needs an API key.");
    expect(missing(providers[1]!)).toBe("Needs a server address.");
    expect(keyVariable("openai")).toBe("OPENAI_API_KEY");
  });
  it("sends only what changed for the local server", () => {
    expect(localServerInput("http://a/v1", "http://a/v1", "")).toBeNull();
    expect(localServerInput("http://a/v1", "http://a/v1", " k ")).toEqual({ provider: "local", key: "k" });
    expect(localServerInput(null, "http://b", "")).toEqual({ provider: "local", baseUrl: "http://b" });
  });
});

describe("provider form", () => {
  it("knows when the form holds something not saved", () => {
    expect(hasUnsaved("http://a/v1", null, "")).toBe(false);
    expect(hasUnsaved("http://a/v1", "http://a/v1 ", "  ")).toBe(false);
    expect(hasUnsaved(null, null, "k")).toBe(true);
    expect(hasUnsaved("http://a/v1", "http://b", "")).toBe(true);
    expect(hasUnsaved("http://a/v1", "", "")).toBe(true);
  });
  it("drops the answer to a request started before the configuration changed", () => {
    const gate = createRequestGate();
    const first = gate.begin();
    expect(first()).toBe(true);
    gate.invalidate();
    expect(first()).toBe(false);
    expect(gate.begin()()).toBe(true);
  });
  it("clears a field after a save only if it still holds what was sent", () => {
    expect(keepIfEdited("abc", "abc", "")).toBe("");
    expect(keepIfEdited("abcd", "abc", "")).toBe("abcd");
    expect(keepIfEdited("x", null, null)).toBe("x");
  });
  it("says that a saved address cannot be removed", () => {
    expect(addressNote("http://a/v1", "  ")).toMatch(/cannot be removed/);
    expect(addressNote("http://a/v1", "http://b")).toBeNull();
    expect(addressNote(null, "")).toBeNull();
  });
});

describe("pending model choice", () => {
  const pick = { provider: "anthropic", model: "v" };
  it("is dropped when its save fails, and kept otherwise", () => {
    expect(pendingAfterSave(pick, pick, false)).toBeNull();
    expect(pendingAfterSave(pick, pick, true)).toBe(pick);
  });
  it("is not dropped by the failure of an earlier pick", () => {
    const later = { provider: "local", model: "" };
    expect(pendingAfterSave(later, pick, false)).toBe(later);
  });
});
