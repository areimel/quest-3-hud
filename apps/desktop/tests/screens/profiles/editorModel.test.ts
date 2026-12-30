import { describe, expect, it } from "vitest";
import { replyApplies } from "../../../renderer/screens/profiles/editorModel";

const command = { name: "profiles.removeGroup", input: { profileId: "a", groupId: "g" } } as const;

describe("replyApplies", () => {
  it("draws a reply only on the profile it was asked for", () => {
    expect(replyApplies("a", command)).toBe(true);
    expect(replyApplies("b", command)).toBe(false);
    expect(replyApplies(undefined, command)).toBe(false);
  });
});
