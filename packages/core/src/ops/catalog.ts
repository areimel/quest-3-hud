// Saved scans and their pictures (protocol 5.7 and 5.8). Pictures stay on disk: operations
// return a path, never bytes.
import { copyFile, mkdir, readdir, stat, writeFile } from "node:fs/promises";
import { isAbsolute, join, resolve } from "node:path";
import { z } from "zod";
import { limits } from "@quest3hud/schema/contract";
import { cleanScan, scanSchema } from "@quest3hud/schema/documents/scan";
import type { Scan } from "@quest3hud/schema/documents/scan";
import { safeIdSchema } from "@quest3hud/schema/documents/shared";
import { cleanTag, flat, lowerInvariant, trim } from "@quest3hud/schema/text";
import { confirmation } from "./confirmation.ts";
import type { OpContext } from "./context.ts";
import { OpError } from "./errors.ts";
import { defineOp, defineOps } from "./types.ts";

/** The title rule of the headset's catalog: the name, else the capitalised label. */
export function scanTitle(scan: Pick<Scan, "label" | "description">): string {
  const name = trim(scan.description.name);
  if (name.length > 0) return name;
  const label = trim(scan.label);
  if (label.length > 0) return label.charAt(0).toUpperCase() + label.slice(1);
  return "Unknown object";
}

const scanView = scanSchema.extend({
  hasPicture: z.boolean().describe("Whether this PC has the picture file."),
});

const scanRow = z.object({
  id: z.string().describe("The scan id."),
  title: z.string().describe("Name, else the capitalised label, else 'Unknown object'."),
  label: z.string().describe("What the detector called it."),
  category: z.string().describe("The description's category."),
  savedUtcMs: z.number().describe("When the headset saved it, Unix milliseconds."),
  tags: z.array(z.string()).describe("Tags."),
  hasPicture: z.boolean().describe("Whether this PC has the picture file."),
});

const idField = safeIdSchema.describe("The scan id.");
const tagField = z.string().describe("A tag, cleaned the way the headset cleans tags.");

async function hasPicture(ctx: OpContext, id: string): Promise<boolean> {
  return (await ctx.pictures.path(id)) !== null;
}

async function viewOf(ctx: OpContext, scan: Scan) {
  return { ...scan, hasPicture: await hasPicture(ctx, scan.id) };
}

async function loadScan(ctx: OpContext, id: string): Promise<Scan> {
  const doc = await ctx.store.get<Scan>(`scan/${id}` as const);
  if (!doc) throw new OpError("not_found", "There is no scan with that id.");
  return doc.body;
}

async function saveScan(ctx: OpContext, scan: Scan): Promise<void> {
  await ctx.store.commit([{ id: `scan/${scan.id}` as const, body: scan }]);
}

function requireTag(text: string): string {
  const tag = cleanTag(text);
  if (tag.length === 0) throw new OpError("invalid", "A tag needs at least one visible character.");
  return tag;
}

/** Newest first; ties by id so that the order is always the same. */
function newestFirst(a: Scan, b: Scan): number {
  return b.savedUtcMs - a.savedUtcMs || (a.id < b.id ? -1 : 1);
}

async function allScans(ctx: OpContext): Promise<Scan[]> {
  return (await ctx.store.list<Scan>("scan")).map((doc) => doc.body);
}

/** The searched text of a scan, one field per line, lowercased. */
function searchable(scan: Scan): string {
  const { category, summary, details } = scan.description;
  return [scanTitle(scan), scan.label, category, summary, ...details, scan.notes, ...scan.tags]
    .map(lowerInvariant)
    .join("\n");
}

const listScans = defineOp({
  name: "catalog.list",
  summary: "Saved scans, newest first, with an optional search and tag filter.",
  input: z.object({
    search: z
      .string()
      .optional()
      .describe("Case-insensitive text to find in the title, label, category, summary, details, notes or tags."),
    tag: tagField.optional().describe("Only scans with exactly this tag, after cleaning."),
    limit: z.int().min(1).optional().describe("The most scans to return; all when left out."),
  }),
  output: z.object({
    scans: z.array(scanRow).describe("Newest first."),
    total: z.number().int().min(0).describe("How many scans match, before the limit."),
  }),
  mutates: false,
  destructive: false,
  async run(ctx, input) {
    const needle = lowerInvariant(flat(input.search ?? "", Number.MAX_SAFE_INTEGER));
    const tag = input.tag === undefined ? undefined : requireTag(input.tag);
    const matched = (await allScans(ctx))
      .sort(newestFirst)
      .filter((scan) => !tag || scan.tags.includes(tag))
      .filter((scan) => needle.length === 0 || searchable(scan).includes(needle));
    const shown = input.limit === undefined ? matched : matched.slice(0, input.limit);
    const scans = await Promise.all(
      shown.map(async (scan) => ({
        id: scan.id,
        title: scanTitle(scan),
        label: scan.label,
        category: scan.description.category,
        savedUtcMs: scan.savedUtcMs,
        tags: scan.tags,
        hasPicture: await hasPicture(ctx, scan.id),
      })),
    );
    return { scans, total: matched.length };
  },
});

const getScan = defineOp({
  name: "catalog.get",
  summary: "One saved scan.",
  input: z.object({ id: idField }),
  output: z.object({ scan: scanView.describe("The scan.") }),
  mutates: false,
  destructive: false,
  async run(ctx, input) {
    return { scan: await viewOf(ctx, await loadScan(ctx, input.id)) };
  },
});

const updateScan = defineOp({
  name: "catalog.update",
  summary: "Change a scan's description, notes or tags. Only the fields given are changed.",
  input: z.object({
    id: idField,
    name: z.string().optional().describe("The name of the object."),
    category: z.string().optional().describe("The category, such as 'Hand tool'."),
    summary: z.string().optional().describe("A one-line summary."),
    details: z.array(z.string()).optional().describe("Detail lines; they replace the old ones."),
    notes: z.string().optional().describe("Notes; line breaks are kept."),
    tags: z.array(z.string()).optional().describe("Tags; they replace the old ones."),
  }),
  output: z.object({ scan: scanView.describe("The scan after the change.") }),
  mutates: true,
  destructive: false,
  async run(ctx, input) {
    const current = await loadScan(ctx, input.id);
    // Headset-owned fields (id, saved time, label, confidence, distance, picture) are kept as stored.
    const next = cleanScan({
      ...current,
      description: {
        name: input.name ?? current.description.name,
        category: input.category ?? current.description.category,
        summary: input.summary ?? current.description.summary,
        details: input.details ?? current.description.details,
      },
      notes: input.notes ?? current.notes,
      tags: input.tags ?? current.tags,
    });
    await saveScan(ctx, next);
    return { scan: await viewOf(ctx, next) };
  },
});

const tagOutput = z.object({
  scan: scanView.describe("The scan."),
  changed: z.boolean().describe("False when nothing had to change."),
});

const addTag = defineOp({
  name: "catalog.addTag",
  summary: "Add a tag to a scan. Refused when the scan already has the most tags allowed.",
  input: z.object({ id: idField, tag: tagField }),
  output: tagOutput,
  mutates: true,
  destructive: false,
  async run(ctx, input) {
    const tag = requireTag(input.tag);
    const current = await loadScan(ctx, input.id);
    if (current.tags.includes(tag)) return { scan: await viewOf(ctx, current), changed: false };
    if (current.tags.length >= limits.scanMaxTags) {
      throw new OpError("refused", `A scan holds at most ${limits.scanMaxTags} tags. Remove one first.`);
    }
    const next = cleanScan({ ...current, tags: [...current.tags, tag] });
    await saveScan(ctx, next);
    return { scan: await viewOf(ctx, next), changed: true };
  },
});

const removeTag = defineOp({
  name: "catalog.removeTag",
  summary: "Remove a tag from a scan. Nothing happens when the scan does not have it.",
  input: z.object({ id: idField, tag: tagField }),
  output: tagOutput,
  mutates: true,
  destructive: false,
  async run(ctx, input) {
    const tag = requireTag(input.tag);
    const current = await loadScan(ctx, input.id);
    if (!current.tags.includes(tag)) return { scan: await viewOf(ctx, current), changed: false };
    const next = cleanScan({ ...current, tags: current.tags.filter((t) => t !== tag) });
    await saveScan(ctx, next);
    return { scan: await viewOf(ctx, next), changed: true };
  },
});

const scanPicture = defineOp({
  name: "catalog.picture",
  summary: "Where a scan's picture file is on this PC. Returns the path, not the picture.",
  input: z.object({ id: idField }),
  output: z.object({
    path: z.string().nullable().describe("Absolute path of the JPEG; null if this PC lacks it."),
    bytes: z.number().int().min(0).nullable().describe("Size of the JPEG, if recorded."),
  }),
  mutates: false,
  destructive: false,
  async run(ctx, input) {
    const scan = await loadScan(ctx, input.id);
    return { path: await ctx.pictures.path(input.id), bytes: scan.picture?.bytes ?? null };
  },
});

const deleteScan = defineOp({
  name: "catalog.delete",
  summary: "Delete a scan and its picture. The headset removes them too.",
  input: z.object({ id: idField }),
  output: z.object({ id: z.string().describe("The id of the deleted scan.") }),
  mutates: true,
  destructive: true,
  async confirm(ctx, input) {
    const scan = await loadScan(ctx, input.id);
    return confirmation(`the scan "${scanTitle(scan)}" (${scan.id})`, input, scan);
  },
  async run(ctx, input) {
    await loadScan(ctx, input.id);
    await ctx.store.commit([{ id: `scan/${input.id}` as const, deleted: true }]);
    await ctx.pictures.remove(input.id);
    return { id: input.id };
  },
});

/** Creates the folder, or accepts one that exists and is empty. */
async function prepareFolder(directory: string): Promise<void> {
  const existing = await stat(directory).catch(() => null);
  if (!existing) {
    await mkdir(directory, { recursive: true, mode: 0o700 });
    return;
  }
  if (!existing.isDirectory() || (await readdir(directory)).length > 0) {
    throw new OpError("refused", "The export folder must be new or empty.");
  }
}

const exportScans = defineOp({
  name: "catalog.export",
  summary: "Write scans as JSON, with their pictures, to a new folder.",
  input: z.object({
    directory: z.string().describe("Absolute path of a folder to create, or of an existing empty one."),
    ids: z.array(idField).optional().describe("Scan ids to export; all scans when left out."),
  }),
  output: z.object({
    directory: z.string().describe("Absolute path of the folder."),
    scansPath: z.string().describe("Absolute path of scans.json."),
    picturesPath: z.string().describe("Absolute path of the pictures folder."),
    scanCount: z.number().int().min(0).describe("How many scans were written."),
    pictureCount: z.number().int().min(0).describe("How many pictures were copied."),
  }),
  // Changes no document, but writes files, so no surface may present it as read-only.
  mutates: true,
  destructive: false,
  async run(ctx, input) {
    const scans = input.ids
      ? await Promise.all(input.ids.map((id) => loadScan(ctx, id)))
      : (await allScans(ctx)).sort(newestFirst);
    // The host's working folder means nothing to the caller, so a relative path is never guessed at.
    if (!isAbsolute(input.directory)) throw new OpError("invalid", "Give the folder as an absolute path.");
    const root = resolve(input.directory);
    await prepareFolder(root);
    const scansPath = join(root, "scans.json");
    const picturesPath = join(root, "pictures");
    await writeFile(scansPath, JSON.stringify({ scans }, null, 2), { mode: 0o600 });
    await mkdir(picturesPath, { mode: 0o700 });
    let pictureCount = 0;
    for (const scan of scans) {
      const source = await ctx.pictures.path(scan.id);
      if (!source) continue;
      await copyFile(source, join(picturesPath, `${scan.id}.jpg`));
      pictureCount++;
    }
    return { directory: root, scansPath, picturesPath, scanCount: scans.length, pictureCount };
  },
});

export const catalogOps = defineOps(
  listScans,
  getScan,
  updateScan,
  addTag,
  removeTag,
  scanPicture,
  deleteScan,
  exportScans,
);
