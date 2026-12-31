import { describe, expect, it } from "vitest";
import {
  compareApplyOrder, compareSendOrder, isDeviceId, isSafeId, newDeviceId, newProfileId,
  noteListDocId, parseDocumentId, peerPrefix, profileDocId,
} from "../src/ids.ts";

describe("document ids", () => {
  it("builds and parses", () => {
    expect(parseDocumentId(profileDocId("desk"))).toEqual({ kind: "profile", key: "desk" });
    expect(parseDocumentId(noteListDocId("to-do"))).toEqual({ kind: "notes", key: "to-do" });
    expect(parseDocumentId("timer")).toEqual({ kind: "timer", key: null });
    for (const bad of ["timer/x", "profile/", "profile/a/b", "chat/1", "", `scan/${"a".repeat(65)}`]) {
      expect(parseDocumentId(bad)).toBeNull();
    }
    expect(isSafeId("a b")).toBe(false);
    expect(() => profileDocId("../x")).toThrow();
  });

  it("orders a batch for sending and applying", () => {
    const batch = [
      { id: "prefs" }, { id: "profile/b", deleted: true }, { id: "notes/a" }, { id: "profile/a" },
    ];
    expect([...batch].sort(compareSendOrder).map((e) => e.id)).toEqual(["profile/a", "notes/a", "prefs", "profile/b"]);
    expect([...batch].sort(compareApplyOrder).map((e) => e.id)).toEqual(["profile/a", "profile/b", "notes/a", "prefs"]);
  });

  it("makes profile ids as the headset does", () => {
    expect(newProfileId("My  Desk!", [])).toBe("my--desk");
    expect(newProfileId("\u8cb7", [])).toBe("profile");
    expect(newProfileId("Desk", ["DESK", "desk-2"])).toBe("desk-3");
  });

  it("checks and makes device ids", () => {
    expect(isDeviceId("hs_0011223344556677", "hs")).toBe(true);
    expect(isDeviceId("hs_0011223344556677", "pc")).toBe(false);
    expect(isDeviceId("hs_00")).toBe(false);
    expect(isDeviceId(newDeviceId("pc"), "pc")).toBe(true);
    expect(isDeviceId(newDeviceId("ph"), "ph")).toBe(true);
    expect(isDeviceId("ph_0011223344556677", "pc")).toBe(false);
    expect([peerPrefix("pc"), peerPrefix("phone")]).toEqual(["pc", "ph"]);
  });
});
