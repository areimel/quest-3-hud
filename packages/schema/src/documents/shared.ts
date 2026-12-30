// Field shapes and number rules used by several document kinds.
import { z } from "zod";
import { isSafeId } from "../ids.ts";

/** Line breaks of the "Joined" rule; a name or note line may hold none. */
export const ANY_LINE_BREAK = /[\r\n\u0085\u2028\u2029]/;
/** Line breaks of the "Flat" rule. */
export const CR_LF = /[\r\n]/;

/** One line of at most `maxLength` units. White space at the ends is accepted. */
export function lineSchema(maxLength: number, breaks: RegExp = CR_LF) {
  return z
    .string()
    .max(maxLength)
    .refine((text) => !breaks.test(text), "holds a line break");
}

export const safeIdSchema = z.string().refine(isSafeId, "not a usable id");

export function rangeSchema(range: { min: number; max: number }) {
  return z.number().min(range.min).max(range.max);
}

export function clamp(value: number, min: number, max: number): number {
  return Math.min(max, Math.max(min, value));
}

/** A whole number within the range; `fallback` for NaN and infinity. */
export function cleanInteger(value: number, min: number, max: number, fallback: number): number {
  return Number.isFinite(value) ? clamp(Math.round(value), min, max) : fallback;
}

/** A setting within its range with at most 3 decimals, as the headset stores 32-bit floats. */
export function cleanSetting(value: number, range: { min: number; max: number; default: number }): number {
  const finite = Number.isFinite(value) ? value : range.default;
  return Math.round(clamp(finite, range.min, range.max) * 1000) / 1000;
}
