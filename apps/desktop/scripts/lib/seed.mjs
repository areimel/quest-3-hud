// Seeds an Electron user-data profile for the screenshot harness and the e2e tests
// (CLAUDE.md, "Screenshots"). With `light` it writes a settings.json that sets light mode; `empty` writes nothing.
// Add sample app data here as screens gain it, with fixed ids and times so runs match.
import { mkdirSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";

export function seedProfile(dirPath, { light = false, empty = false } = {}) {
  const dir = resolve(dirPath);
  mkdirSync(dir, { recursive: true });
  if (empty || !light) return;
  writeFileSync(join(dir, "settings.json"), JSON.stringify({ version: 1, values: { mode: "light" } }) + "\n");
}
