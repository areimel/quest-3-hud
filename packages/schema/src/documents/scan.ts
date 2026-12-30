// `scan/<id>` (protocol 5.7). The clean rules follow ScanDescription.Normalise and
// ScanEntry.CleanNotesAndTags. The headset's `imageFile` is never part of the body.
import { z } from "zod";
import { limits } from "../contract.ts";
import { block, cleanTags, flat, trim } from "../text.ts";
import { clamp, cleanInteger, lineSchema, safeIdSchema } from "./shared.ts";

const { maxNameLength, maxCategoryLength, maxSummaryLength, maxDetails, maxDetailLength } =
  limits.scanDescription;

export const scanDescriptionSchema = z.object({
  name: lineSchema(maxNameLength),
  category: lineSchema(maxCategoryLength),
  summary: lineSchema(maxSummaryLength),
  details: z.array(lineSchema(maxDetailLength)).max(maxDetails),
});

export const scanPictureSchema = z.object({
  /** Of the JPEG file. */
  sha256: z.string().regex(/^[0-9a-f]{64}$/),
  bytes: z.int().min(0),
});

export const scanSchema = z.object({
  id: safeIdSchema,
  savedUtcMs: z.int().min(0),
  label: lineSchema(limits.scanLabelMaxLength),
  confidence: z.number().min(0).max(1),
  /** 0 when unknown. */
  distanceMetres: z.number().min(0).max(limits.scanDistanceMaxMetres),
  description: scanDescriptionSchema,
  notes: z.string().max(limits.scanNotesMaxLength),
  tags: z.array(lineSchema(limits.scanTagMaxLength)).max(limits.scanMaxTags),
  picture: scanPictureSchema.optional(),
});

export type ScanDescription = z.output<typeof scanDescriptionSchema>;
export type ScanPicture = z.output<typeof scanPictureSchema>;
export type Scan = z.output<typeof scanSchema>;

/** The fields the PC may change; the headset takes only these for a scan it has. */
export const SCAN_EDITABLE_FIELDS = ["description", "notes", "tags"] as const;

export function emptyScanDescription(): ScanDescription {
  return { name: "", category: "", summary: "", details: [] };
}

/** The title rule of the headset's catalog: the name, else the capitalised label. */
export function scanTitle(scan: Pick<Scan, "label" | "description">): string {
  const name = trim(scan.description.name);
  if (name.length > 0) return name;
  const label = trim(scan.label);
  if (label.length > 0) return label.charAt(0).toUpperCase() + label.slice(1);
  return "Unknown object";
}

export function cleanScanDescription(description: ScanDescription): ScanDescription {
  return {
    name: flat(description.name, maxNameLength),
    category: flat(description.category, maxCategoryLength),
    summary: flat(description.summary, maxSummaryLength),
    details: description.details
      .map((detail) => flat(detail, maxDetailLength))
      .filter((detail) => detail.length > 0)
      .slice(0, maxDetails),
  };
}

export function cleanScan(scan: Scan): Scan {
  const within = (value: number, max: number) => (Number.isFinite(value) ? clamp(value, 0, max) : 0);
  return {
    id: scan.id,
    savedUtcMs: cleanInteger(scan.savedUtcMs, 0, Number.MAX_SAFE_INTEGER, 0),
    label: flat(scan.label, limits.scanLabelMaxLength),
    confidence: within(scan.confidence, 1),
    distanceMetres: within(scan.distanceMetres, limits.scanDistanceMaxMetres),
    description: cleanScanDescription(scan.description),
    notes: block(scan.notes, limits.scanNotesMaxLength),
    tags: cleanTags(scan.tags),
    ...(scan.picture ? { picture: { sha256: scan.picture.sha256, bytes: scan.picture.bytes } } : {}),
  };
}
