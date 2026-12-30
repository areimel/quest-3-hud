import { mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import type { Scan } from "@quest3hud/schema/documents/scan";
import { SCAN_EDITABLE_FIELDS } from "@quest3hud/schema/documents/scan";
import { scanTitle } from "@quest3hud/schema/documents/scan";
import { catalogOps } from "../../src/ops/catalog.ts";
import type { OpContext } from "../../src/ops/context.ts";
import { createRegistry } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";
import type { TestContext } from "../../src/ops/testing.ts";

const registry = createRegistry([...catalogOps]);

async function run<T>(ctx: OpContext, name: string, input?: unknown): Promise<T> {
  const result = await registry.invoke(ctx, name, input);
  return result.output as T;
}

async function failureOf(promise: Promise<unknown>): Promise<{ code: string; message: string }> {
  try {
    await promise;
  } catch (error) {
    return error as { code: string; message: string };
  }
  throw new Error("Expected the operation to fail.");
}

function scan(id: string, savedUtcMs: number, overrides: Partial<Scan> = {}): Scan {
  return {
    id,
    savedUtcMs,
    label: "scissors",
    confidence: 0.9,
    distanceMetres: 0.5,
    description: {
      name: "Scissors",
      category: "Hand tool",
      summary: "General-purpose scissors.",
      details: ["Stainless steel"],
    },
    notes: "Left drawer",
    tags: ["tool", "bench"],
    ...overrides,
  };
}

const PICTURE_BYTES = new Uint8Array([0xff, 0xd8, 0xff, 0xd9]);

// Newest first: mug (3000), bottle (2000), scissors (1000).
const mug = scan("mug1", 3000, {
  label: "mug",
  description: { name: "", category: "Kitchen", summary: "", details: [] },
  notes: "",
  tags: ["kitchen"],
  picture: { sha256: "a".repeat(64), bytes: PICTURE_BYTES.length },
});
const bottle = scan("bottle2", 2000, {
  label: "bottle",
  description: { name: "Water bottle", category: "Kitchen", summary: "Steel, 750 ml.", details: [] },
  notes: "",
  tags: ["bench"],
});
const scissors = scan("scis3", 1000);

function seeded(overrides?: Partial<OpContext>): TestContext {
  return createTestContext({
    documents: {
      "scan/mug1": mug,
      "scan/bottle2": bottle,
      "scan/scis3": scissors,
    },
    pictures: { mug1: PICTURE_BYTES },
    overrides,
  });
}

describe("scanTitle", () => {
  it("uses the name, then the capitalised label, then a fallback", () => {
    expect(scanTitle(scissors)).toBe("Scissors");
    expect(scanTitle(mug)).toBe("Mug");
    expect(scanTitle({ label: "  ", description: { name: " ", category: "", summary: "", details: [] } })).toBe(
      "Unknown object",
    );
  });
});

describe("catalog.list", () => {
  it("lists newest first with compact rows and the picture flag", async () => {
    const result = await run<{ scans: { id: string; title: string; hasPicture: boolean }[]; total: number }>(
      seeded(),
      "catalog.list",
    );
    expect(result.total).toBe(3);
    expect(result.scans.map((row) => row.id)).toEqual(["mug1", "bottle2", "scis3"]);
    expect(result.scans.map((row) => row.hasPicture)).toEqual([true, false, false]);
    expect(result.scans[0]).toEqual({
      id: "mug1",
      title: "Mug",
      label: "mug",
      category: "Kitchen",
      savedUtcMs: 3000,
      tags: ["kitchen"],
      hasPicture: true,
    });
  });

  it("searches case-insensitively over the text fields", async () => {
    const find = (search: string) =>
      run<{ scans: { id: string }[]; total: number }>(seeded(), "catalog.list", { search });
    expect((await find("DRAWER")).scans.map((row) => row.id)).toEqual(["scis3"]);
    expect((await find("kitchen")).scans.map((row) => row.id)).toEqual(["mug1", "bottle2"]);
    expect((await find("750 ML")).scans.map((row) => row.id)).toEqual(["bottle2"]);
    expect((await find("water bottle")).total).toBe(1);
    expect((await find("no such thing")).total).toBe(0);
  });

  it("filters by an exact tag after cleaning", async () => {
    const result = await run<{ scans: { id: string }[]; total: number }>(seeded(), "catalog.list", {
      tag: "  BENCH ",
    });
    expect(result.scans.map((row) => row.id)).toEqual(["bottle2", "scis3"]);
    expect(result.total).toBe(2);
    const partial = await run<{ total: number }>(seeded(), "catalog.list", { tag: "ben" });
    expect(partial.total).toBe(0);
  });

  it("limits the rows but keeps the total", async () => {
    const result = await run<{ scans: { id: string }[]; total: number }>(seeded(), "catalog.list", { limit: 1 });
    expect(result.scans.map((row) => row.id)).toEqual(["mug1"]);
    expect(result.total).toBe(3);
  });

  it("refuses a tag filter that cleans to nothing", async () => {
    const error = await failureOf(registry.invoke(seeded(), "catalog.list", { tag: "   " }));
    expect(error.code).toBe("invalid");
  });
});

describe("catalog.get", () => {
  it("returns the scan with its picture flag", async () => {
    const result = await run<{ scan: { id: string; hasPicture: boolean; picture?: { bytes: number } } }>(
      seeded(),
      "catalog.get",
      { id: "mug1" },
    );
    expect(result.scan.id).toBe("mug1");
    expect(result.scan.hasPicture).toBe(true);
    expect(result.scan.picture?.bytes).toBe(PICTURE_BYTES.length);
  });

  it("is not_found for an unknown id", async () => {
    const error = await failureOf(registry.invoke(seeded(), "catalog.get", { id: "nope" }));
    expect(error.code).toBe("not_found");
  });
});

describe("catalog.update", () => {
  it("changes only the editable fields and cleans them", async () => {
    const ctx = seeded();
    const result = await run<{ scan: Scan }>(ctx, "catalog.update", {
      id: "scis3",
      name: "  Scissors\nBlades  ",
      notes: "Left drawer\r\nNeeds sharpening.",
      tags: ["Tool", "TOOL", "New", ""],
    });
    expect(result.scan.description.name).toBe("Scissors Blades");
    expect(result.scan.notes).toBe("Left drawer\nNeeds sharpening.");
    expect(result.scan.tags).toEqual(["tool", "new"]);
    expect(result.scan.description.category).toBe("Hand tool");

    const stored = (await ctx.store.get<Scan>("scan/scis3"))?.body;
    const { hasPicture, ...view } = result.scan as Scan & { hasPicture: boolean };
    expect(stored).toEqual(view);
    expect(hasPicture).toBe(false);
    const headsetOwned = { id: "scis3", savedUtcMs: 1000, label: "scissors", confidence: 0.9, distanceMetres: 0.5 };
    expect(stored).toMatchObject(headsetOwned);
    expect(SCAN_EDITABLE_FIELDS).toEqual(["description", "notes", "tags"]);
  });

  it("refuses fields the headset owns", async () => {
    const error = await failureOf(registry.invoke(seeded(), "catalog.update", { id: "scis3", label: "knife" }));
    expect(error.code).toBe("invalid");
  });

  it("is not_found for an unknown id", async () => {
    const error = await failureOf(registry.invoke(seeded(), "catalog.update", { id: "nope", notes: "x" }));
    expect(error.code).toBe("not_found");
  });
});

describe("catalog.addTag and catalog.removeTag", () => {
  it("adds a cleaned tag once and reports the change", async () => {
    const ctx = seeded();
    const added = await run<{ scan: Scan; changed: boolean }>(ctx, "catalog.addTag", { id: "scis3", tag: " Sharp " });
    expect(added.changed).toBe(true);
    expect(added.scan.tags).toEqual(["tool", "bench", "sharp"]);

    const again = await run<{ changed: boolean }>(ctx, "catalog.addTag", { id: "scis3", tag: "sharp" });
    expect(again.changed).toBe(false);
    expect((await ctx.store.get<Scan>("scan/scis3"))?.body.tags).toEqual(["tool", "bench", "sharp"]);
  });

  it("refuses a new tag when the scan already has the most allowed", async () => {
    const full = scan("full4", 500, {
      tags: ["a", "b", "c", "d", "e", "f", "g", "h"],
    });
    const ctx = createTestContext({ documents: { "scan/full4": full } });
    const error = await failureOf(registry.invoke(ctx, "catalog.addTag", { id: "full4", tag: "ninth" }));
    expect(error.code).toBe("refused");
    // A tag it already has is not a new one, so the limit does not apply.
    const same = await run<{ changed: boolean }>(ctx, "catalog.addTag", { id: "full4", tag: "h" });
    expect(same.changed).toBe(false);
  });

  it("removes a tag, and does nothing when it is absent", async () => {
    const ctx = seeded();
    const removed = await run<{ scan: Scan; changed: boolean }>(ctx, "catalog.removeTag", {
      id: "scis3",
      tag: "BENCH",
    });
    expect(removed.changed).toBe(true);
    expect(removed.scan.tags).toEqual(["tool"]);

    const absent = await run<{ changed: boolean }>(ctx, "catalog.removeTag", { id: "scis3", tag: "bench" });
    expect(absent.changed).toBe(false);
  });

  it("rejects a tag that cleans to nothing", async () => {
    const error = await failureOf(registry.invoke(seeded(), "catalog.addTag", { id: "scis3", tag: "  " }));
    expect(error.code).toBe("invalid");
  });
});

describe("catalog.delete", () => {
  it("removes the scan document and its picture", async () => {
    const ctx = seeded();
    const result = await run<{ id: string }>(ctx, "catalog.delete", { id: "mug1" });
    expect(result.id).toBe("mug1");
    expect(await ctx.store.get("scan/mug1")).toBeNull();
    expect(await ctx.pictures.path("mug1")).toBeNull();
    expect(await ctx.pictures.read("mug1")).toBeNull();
    expect(registry.getOp("catalog.delete")?.destructive).toBe(true);
  });

  it("is not_found for an unknown id", async () => {
    const error = await failureOf(registry.invoke(seeded(), "catalog.delete", { id: "nope" }));
    expect(error.code).toBe("not_found");
  });
});

describe("catalog.picture", () => {
  it("returns a path and size, never the bytes", async () => {
    const result = await run<Record<string, unknown>>(seeded(), "catalog.picture", { id: "mug1" });
    expect(result).toEqual({ path: "/test/pictures/mug1.jpg", bytes: PICTURE_BYTES.length });
    expect(Object.keys(result).sort()).toEqual(["bytes", "path"]);
  });

  it("returns null when there is no picture", async () => {
    const result = await run<{ path: string | null; bytes: number | null }>(seeded(), "catalog.picture", {
      id: "scis3",
    });
    expect(result).toEqual({ path: null, bytes: null });
  });
});

describe("catalog.export", () => {
  let root: string;
  let source: string;

  beforeEach(async () => {
    root = await mkdtemp(join(tmpdir(), "catalog-export-"));
    source = join(root, "source-mug1.jpg");
    await writeFile(source, PICTURE_BYTES);
  });

  afterEach(async () => {
    await rm(root, { recursive: true, force: true });
  });

  const exporting = () =>
    seeded({
      pictures: {
        path: async (id) => (id === "mug1" ? source : null),
        read: async () => null,
        remove: async () => {},
      },
    });

  it("writes scans.json and copies pictures into a new folder", async () => {
    const target = join(root, "out");
    const result = await run<{
      directory: string;
      scansPath: string;
      picturesPath: string;
      scanCount: number;
      pictureCount: number;
    }>(exporting(), "catalog.export", { directory: target });

    expect(result.directory).toBe(target);
    expect(result.scanCount).toBe(3);
    expect(result.pictureCount).toBe(1);
    const json = JSON.parse(await readFile(result.scansPath, "utf8")) as { scans: Scan[] };
    expect(json.scans.map((s) => s.id)).toEqual(["mug1", "bottle2", "scis3"]);
    const copied = await readFile(join(result.picturesPath, "mug1.jpg"));
    expect(new Uint8Array(copied)).toEqual(PICTURE_BYTES);
  });

  it("exports only the ids given", async () => {
    const result = await run<{ scanCount: number }>(exporting(), "catalog.export", {
      directory: join(root, "some"),
      ids: ["scis3"],
    });
    expect(result.scanCount).toBe(1);
  });

  it("accepts an existing empty folder", async () => {
    const target = join(root, "empty");
    await mkdir(target);
    const result = await run<{ scanCount: number }>(exporting(), "catalog.export", { directory: target });
    expect(result.scanCount).toBe(3);
  });

  it("refuses a folder that is not empty", async () => {
    const target = join(root, "used");
    await mkdir(target);
    await writeFile(join(target, "keep.txt"), "hello");
    const error = await failureOf(registry.invoke(exporting(), "catalog.export", { directory: target }));
    expect(error.code).toBe("refused");
    expect(await readFile(join(target, "keep.txt"), "utf8")).toBe("hello");
  });

  it("is not_found for an unknown id", async () => {
    const error = await failureOf(
      registry.invoke(exporting(), "catalog.export", { directory: join(root, "x"), ids: ["nope"] }),
    );
    expect(error.code).toBe("not_found");
  });
});

describe("catalog registration", () => {
  it("registers every operation without a conflict", () => {
    expect(() => createRegistry([...catalogOps])).not.toThrow();
    expect(catalogOps.map((op) => op.name)).toEqual([
      "catalog.list",
      "catalog.get",
      "catalog.update",
      "catalog.addTag",
      "catalog.removeTag",
      "catalog.picture",
      "catalog.delete",
      "catalog.export",
    ]);
  });
});
