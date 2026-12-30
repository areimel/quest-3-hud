import { brand } from "../../shared/brand";
import { isObject } from "../../shared/isObject";
import { healSettingsPatch, type Settings } from "../../shared/settings";

export const BUNDLE_VERSION = 1;

/** Pure. The app's own preferences in one file; HUD data belongs to the companion service. */
export interface Bundle { format: string; version: number; exportedAt: string; settings: Settings }

export function buildBundle(settings: Settings, now: Date = new Date()): Bundle {
  return { format: brand.packageName, version: BUNDLE_VERSION, exportedAt: now.toISOString(), settings };
}

/** The valid settings in the file, or null when it is not one of our exports or comes from a newer version. */
export function healBundle(raw: unknown): { settings: Partial<Settings> } | null {
  if (!isObject(raw) || raw.format !== brand.packageName) return null;
  if (typeof raw.version !== "number" || !Number.isInteger(raw.version) || raw.version < 1 || raw.version > BUNDLE_VERSION) return null;
  return { settings: healSettingsPatch(raw.settings) };
}
