import { describe, expect, it } from "vitest";
import { argvLink, parseDeepLink } from "../../electron/features/deepLinkParse";

describe("parseDeepLink", () => {
  it("reads a screen and an optional item", () => {
    expect(parseDeepLink("quest3hud://open/notes")).toEqual({ screen: "notes" });
    expect(parseDeepLink("quest3hud://open/catalog/ab-12_X/")).toEqual({ screen: "catalog", itemId: "ab-12_X" });
  });
  it("refuses everything else", () => {
    for (const url of [
      "", "other://open/notes", "quest3hud://notes", "quest3hud://open", "quest3hud://open/Notes", "quest3hud://open/notes/a/b",
      "quest3hud://open/notes?x=1", "quest3hud://open/notes#a", "quest3hud://open/notes/..", `quest3hud://open/notes/${"a".repeat(65)}`,
    ]) expect(parseDeepLink(url), url).toBeNull();
  });
});

describe("argvLink", () => {
  it("takes the first link after the executable and stops at --", () => {
    expect(argvLink(["app", "--flag", "quest3hud://open/timer", "quest3hud://open/notes"])).toEqual({ screen: "timer" });
    expect(argvLink(["app", "--", "quest3hud://open/timer"])).toBeNull();
    expect(argvLink(["quest3hud://open/timer"])).toBeNull();
  });
});
