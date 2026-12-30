// Writes src/shipped.generated.ts from the headset's shipped JSON, the one source of truth.
// Run from packages/schema: pnpm exec tsx scripts/generate-shipped.ts
import { readFileSync, readdirSync, writeFileSync } from "node:fs";
import { fileURLToPath, pathToFileURL } from "node:url";

/** The shipped JSON, relative to this file. The Unity app ships these files; they are never moved. */
export const PROFILES_DIR = new URL("../../../apps/vr/Assets/Hud/Resources/hud/profiles/", import.meta.url);
export const THEMES_DIR = new URL("../../../apps/vr/Assets/Hud/Resources/hud/themes/", import.meta.url);
export const OUTPUT_FILE = new URL("../src/shipped.generated.ts", import.meta.url);

type Json = Record<string, unknown>;

const byFileName = new Intl.Collator("en", { numeric: true });

/** The `.json` files of a folder, parsed, in file-name order (the numeric prefix sets the order). */
export function readShippedFolder(folder: URL): Json[] {
  return readdirSync(folder)
    .filter((name) => name.endsWith(".json"))
    .sort(byFileName.compare)
    .map((name) => JSON.parse(readFileSync(new URL(name, folder), "utf8")) as Json);
}

const TYPE_OF_VALUE: Record<string, string> = { string: "string", number: "number", boolean: "boolean" };

/** One field per key, typed from the JSON values. Every theme must have the same keys and value types. */
function themeInterface(themes: readonly Json[]): string {
  const first = themes[0];
  if (!first) throw new Error("No shipped themes to generate from.");
  const keys = Object.keys(first);
  const lines = keys.map((key) => {
    const kind = typeof first[key];
    const type = TYPE_OF_VALUE[kind];
    if (!type) throw new Error(`Theme field ${key} has a type that cannot be generated: ${kind}.`);
    for (const theme of themes) {
      if (typeof theme[key] !== kind || Object.keys(theme).length !== keys.length) {
        throw new Error(`Theme ${String(theme.id)} does not match the other themes at field ${key}.`);
      }
    }
    return `  ${key}: ${type};`;
  });
  return `export interface ShippedTheme {\n${lines.join("\n")}\n}`;
}

const IDENTIFIER = /^[A-Za-z_$][A-Za-z0-9_$]*$/;

/** A JSON value as a TypeScript literal: two-space indent, keys in source order, trailing newline added by the caller. */
function literal(value: unknown, indent: string): string {
  if (Array.isArray(value)) {
    if (value.length === 0) return "[]";
    const inner = indent + "  ";
    return `[\n${value.map((item) => `${inner}${literal(item, inner)},`).join("\n")}\n${indent}]`;
  }
  if (value !== null && typeof value === "object") {
    const entries = Object.entries(value);
    if (entries.length === 0) return "{}";
    const inner = indent + "  ";
    const lines = entries.map(([key, item]) => {
      const name = IDENTIFIER.test(key) ? key : JSON.stringify(key);
      return `${inner}${name}: ${literal(item, inner)},`;
    });
    return `{\n${lines.join("\n")}\n${indent}}`;
  }
  return JSON.stringify(value);
}

const HEADER = `// GENERATED FILE. Do not edit by hand.
// Source: apps/vr/Assets/Hud/Resources/hud/profiles/*.json and themes/*.json, in file-name order.
// Regenerate from packages/schema with: pnpm exec tsx scripts/generate-shipped.ts
// The test in tests/shipped.test.ts fails when this file is out of date.
`;

const PROFILE_TYPES = `import type { FollowMode, SectionId, WidgetId, ThemeId } from "./contract.ts";

export interface ShippedWidgetRaw {
  widget: WidgetId;
  options?: Record<string, string>;
}

export interface ShippedGroupRaw {
  id: string;
  section: SectionId;
  widgets: ShippedWidgetRaw[];
}

/** A shipped profile as the file holds it: follow and options may omit fields the cleaning fills in. */
export interface ShippedProfileRaw {
  version: number;
  id: string;
  name: string;
  themeId: ThemeId;
  follow: {
    mode: FollowMode;
    swayStrength?: number;
    deadZoneDegrees: number;
    pitchDeadZoneDegrees?: number;
    easeSeconds: number;
    distance: number;
    scale: number;
  };
  groups: ShippedGroupRaw[];
}`;

/** The text of src/shipped.generated.ts for the given parsed profiles and themes, in order. */
export function renderShipped(profiles: readonly Json[], themes: readonly Json[]): string {
  return [
    HEADER,
    PROFILE_TYPES,
    "",
    themeInterface(themes),
    "",
    `export const shippedProfilesRaw: ShippedProfileRaw[] = ${literal(profiles, "")};`,
    "",
    `export const shippedThemesRaw: ShippedTheme[] = ${literal(themes, "")};`,
    "",
  ].join("\n");
}

function main(): void {
  const text = renderShipped(readShippedFolder(PROFILES_DIR), readShippedFolder(THEMES_DIR));
  writeFileSync(OUTPUT_FILE, text);
  console.log(`Wrote ${fileURLToPath(OUTPUT_FILE)}`);
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) main();
