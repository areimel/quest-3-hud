// Seeds an Electron user-data profile for the screenshot harness and the e2e tests
// (CLAUDE.md, "Screenshots"). With `light` it writes a settings.json that sets light mode; `empty` writes nothing.
// HUD data is not seeded here: it belongs to the companion service (HUD_HOME inside the profile).
import { mkdirSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";

export function seedProfile(dirPath, { light = false, empty = false } = {}) {
  const dir = resolve(dirPath);
  mkdirSync(dir, { recursive: true });
  if (empty || !light) return;
  writeFileSync(join(dir, "settings.json"), JSON.stringify({ version: 1, values: { mode: "light" } }) + "\n");
}
