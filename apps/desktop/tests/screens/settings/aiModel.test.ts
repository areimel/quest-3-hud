import { describe, expect, it } from "vitest";
import { keyVariable, localServerInput, missing, pickProvider, shownChoice } from "../../../renderer/screens/settings/aiModel";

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
