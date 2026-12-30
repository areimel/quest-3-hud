import { brand } from "./brand";
import { isObject } from "./collections/heal";

export type ModeSetting = "system" | "light" | "dark";
export type ResolvedMode = "light" | "dark";
export interface Settings {
  mode: ModeSetting;
  closeToTray: boolean;      // default false
  notifications: boolean;    // default true
}
// file settings.json = { version, values }. Adding a key with a default needs no bump: an older file simply
// lacks it and heals to the default. Bump only when a stored key changes meaning, with a migration here.
export const SETTINGS_VERSION = 1;

export const MODES: readonly ModeSetting[] = ["system", "light", "dark"];

/**
 * --background per mode, for BrowserWindow backgroundColor (no flash before the page paints). The palette lives in
 * renderer/styles/theme.css; tests/theme.test.ts fails when these two drift from it.
 */
export const WINDOW_BG: Record<ResolvedMode, string> = { dark: "#0A1417", light: "#EDF3F2" };

/** "system" follows the OS preference; anything else is taken as is. */
export function resolveMode(mode: ModeSetting, systemDark: boolean): ResolvedMode {
  return mode === "system" ? (systemDark ? "dark" : "light") : mode;
}

export function defaultSettings(): Settings {
  return { mode: brand.defaultMode, closeToTray: false, notifications: true };
}

/** Keeps only the keys whose value is valid, so a patch and a stored file share one rule set. */
export function healSettingsPatch(raw: unknown): Partial<Settings> {
  const out: Partial<Settings> = {};
  if (!isObject(raw)) return out;
  if (MODES.includes(raw.mode as ModeSetting)) out.mode = raw.mode as ModeSetting;
  if (typeof raw.closeToTray === "boolean") out.closeToTray = raw.closeToTray;
  if (typeof raw.notifications === "boolean") out.notifications = raw.notifications;
  return out;
}

/**
 * What a parsed settings.json is: usable (`ok`, including a bare values object), written by a newer
 * version (`newer`: read defaults, never overwrite), or not settings at all (`damaged`).
 */
export function classifySettingsFile(raw: unknown): "ok" | "newer" | "damaged" {
  if (!isObject(raw)) return "damaged";
  if (!isObject(raw.values)) return "values" in raw || "version" in raw ? "damaged" : "ok";
  if (typeof raw.version !== "number") return "damaged";
  return raw.version > SETTINGS_VERSION ? "newer" : "ok";
}

/**
 * Accepts the stored envelope `{ version, values }` or a bare values object. A file written by a newer
 * version (higher `version`) is not understood and gives the defaults; missing or bad keys get defaults.
 */
export function healSettings(raw: unknown): Settings {
  let values: unknown = raw;
  if (isObject(raw) && isObject(raw.values)) {
    if (typeof raw.version !== "number" || raw.version > SETTINGS_VERSION) return defaultSettings();
    values = raw.values;
  }
  return { ...defaultSettings(), ...healSettingsPatch(values) };
}
