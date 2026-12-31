import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { cleanBody, defaultDocuments, documentKinds, parseDocument } from "../src/documents/kinds.ts";
import type { DocumentKind } from "../src/contract.ts";
import { defaultProfile, freeGroupId } from "../src/documents/profile.ts";
import type { Profile } from "../src/documents/profile.ts";
import { documentKind } from "../src/ids.ts";

const protocolText = readFileSync(new URL("../../../docs/companion/protocol.md", import.meta.url), "utf8");

/** The JSON blocks of section 5, keyed by the kind each shows. */
function examples(): Record<DocumentKind, any> {
  const section = protocolText.slice(protocolText.indexOf("\n## 5."), protocolText.indexOf("\n## 6."));
  const blocks = [...section.matchAll(/```json\n([\s\S]*?)```/g)].map((match) => JSON.parse(match[1]!));
  const [profile, notes, timer, weather, prefs, scan] = blocks;
  return { profile, notes, timer, weather, prefs, scan };
}

const example = examples();
const idOf = (kind: DocumentKind) =>
  kind === "profile" || kind === "notes" || kind === "scan" ? `${kind}/${example[kind].id}` : kind;
const reject = (id: string, body: unknown) => {
  const result = parseDocument(id, body);
  return result.ok ? "ok" : result.code;
};

describe("protocol examples", () => {
  it.each(Object.keys(documentKinds) as DocumentKind[])("accepts %s unchanged", (kind) => {
    const result = parseDocument(idOf(kind), example[kind]);
    expect(result).toEqual({ ok: true, kind, id: idOf(kind), body: example[kind] });
  });

  it("ignores unknown and null properties and never emits local fields", () => {
    const scan = parseDocument(idOf("scan"), { ...example.scan, imageFile: "a.jpg", picture: null });
    expect(scan.ok && Object.keys(scan.body)).not.toContain("imageFile");
    expect(scan.ok && Object.keys(scan.body)).not.toContain("picture");
    const timer = parseDocument("timer", { ...example.timer, defaultModeKey: "desk" });
    expect(timer.ok && timer.body).toEqual(example.timer);
  });
});

describe("where both languages agree (protocol 1, 5.3)", () => {
  it("drops a null option value, which does not count against the limit", () => {
    const [group] = example.profile.groups;
    const options = Object.fromEntries(Array.from({ length: 16 }, (_, i) => [`k${i}`, "v"]));
    const widgets = [{ widget: "timers", options: { ...options, gone: null } }];
    const result = parseDocument("profile/desk", { ...example.profile, groups: [{ ...group, widgets }] });
    expect(result.ok && (result.body as Profile).groups[0]?.widgets[0]?.options).toEqual(options);
  });

  it("keeps a new group id within the id length", () => {
    const stem = `g-${"x".repeat(58)}`;
    expect(freeGroupId("X".repeat(80), new Set())).toBe(stem);
    expect(freeGroupId("X".repeat(80), new Set([stem]))).toBe(`${stem}-2`);
  });
});

describe("rejection", () => {
  const notes = example.notes;
  const line = notes.lines[0];

  it("reports limits", () => {
    expect(reject("notes/to-do", { ...notes, lines: Array(31).fill(line) })).toBe("limit");
    expect(reject("notes/to-do", { ...notes, name: "x".repeat(25) })).toBe("limit");
    expect(reject("scan/" + example.scan.id, { ...example.scan, tags: Array(9).fill("a") })).toBe("limit");
  });

  it("reports invalid values", () => {
    expect(reject("timer", { ...example.timer, durationMs: 999 })).toBe("invalid");
    expect(reject("timer", { ...example.timer, mode: "countdown" })).toBe("invalid");
    expect(reject("timer", { ...example.timer, label: undefined })).toBe("invalid");
    expect(reject("prefs", { ...example.prefs, brightness: 0.1 })).toBe("invalid");
    expect(reject("notes/to-do", { ...notes, lines: [{ ...line, text: "a\nb" }] })).toBe("invalid");
    const groups = example.profile.groups;
    expect(reject("profile/desk", { ...example.profile, groups: [groups[0], groups[0]] })).toBe("invalid");
    expect(reject("profile/desk", { ...example.profile, groups: [{ ...groups[0], section: "Centre" }] })).toBe("invalid");
    expect(reject("profile/desk", { ...example.profile, version: 1 })).toBe("invalid");
  });

  it("reports ids, kinds and size", () => {
    expect(reject("notes/other", notes)).toBe("id-mismatch");
    expect(reject("chat/1", notes)).toBe("unknown-kind");
    expect(reject("notes/to-do", { ...notes, extra: "x".repeat(70000) })).toBe("too-large");
    expect(reject("notes/to-do", undefined)).toBe("invalid");
  });

  it("does not quote content", () => {
    const options = { "secret-key": "s".repeat(81) };
    const groups = [{ id: "g", section: "Left", widgets: [{ widget: "notes", options }] }];
    const result = parseDocument("profile/desk", { ...example.profile, groups });
    expect(!result.ok && result.message).not.toMatch(/secret|sss/);
  });
});

describe("effect levels in prefs", () => {
  const { glow, displayTexture, glass, motes, ...older } = example.prefs;

  it("reads the default for one that is left out", () => {
    const result = parseDocument("prefs", older);
    expect(result).toMatchObject({
      ok: true,
      body: { glow: "Full", displayTexture: "Full", glass: "Full", motes: "Low" },
    });
  });

  it("refuses a value that is not a level", () => {
    expect(reject("prefs", { ...example.prefs, glow: "Medium" })).toBe("invalid");
  });
});

describe("cleaning", () => {
  const messy: Record<DocumentKind, any> = {
    profile: {
      ...example.profile,
      name: "  A\nvery " + "long ".repeat(20),
      themeId: "",
      follow: { ...example.profile.follow, distance: 9, scale: 1.23456 },
      groups: [
        { id: "a", section: "Left", widgets: [{ widget: "notes", options: { list: "To-do", page: "2" } }] },
        { id: "a", section: "Centre", widgets: [{ widget: "clock", options: {} }] },
        { id: "", section: "Right", widgets: [] },
        { id: "", section: "Right", widgets: [{ widget: "clock", options: { x: "v".repeat(100) } }] },
      ],
    },
    notes: { id: "to-do", name: " \n ", lines: [{ text: " ", isCheckbox: true, done: true }, { text: "a\nb " + "c".repeat(90), isCheckbox: false, done: true }] },
    timer: { ...example.timer, durationMs: 5, label: " a\nb " + "c".repeat(60), completedPomodoros: -1 },
    weather: { ...example.weather, hasLocation: false },
    prefs: { ...example.prefs, activeProfileId: "", brightness: 4, visor: { curveRadius: 0.1 } },
    scan: {
      ...example.scan,
      notes: " a\r\nb " + "c".repeat(500),
      tags: [" A ", "a", ""],
      description: { ...example.scan.description, details: ["", " x ", ..."abcdefg"] },
    },
  };

  it.each(Object.keys(messy) as DocumentKind[])("makes a valid %s, once and for all", (kind) => {
    const clean = cleanBody(kind, messy[kind]);
    expect(documentKinds[kind].schema.safeParse(clean).success).toBe(true);
    expect(cleanBody(kind, clean as never)).toEqual(clean);
  });

  it("normalises a profile as the headset does", () => {
    const clean = cleanBody("profile", messy.profile);
    expect(clean.themeId).toBe("aegis");
    expect(clean.follow).toMatchObject({ distance: 2.5, scale: 1.235 });
    expect(clean.groups.map((g) => g.id)).toEqual(["a", "g-right"]);
    expect(clean.unplaced?.map((g) => [g.id, g.section])).toEqual([["g-centre", "Centre"]]);
    expect(clean.groups[0]?.widgets[0]?.options).toEqual({ list: "To-do" });
  });
});

describe("defaults", () => {
  it("pass their own schema unchanged", () => {
    for (const { id, body } of defaultDocuments()) {
      expect(parseDocument(id, body), id).toEqual({ ok: true, kind: documentKind(id), id, body });
    }
    const profile = defaultProfile("new", "New");
    expect(parseDocument("profile/new", profile).ok).toBe(true);
    expect(cleanBody("profile", profile)).toEqual(profile);
  });
});
