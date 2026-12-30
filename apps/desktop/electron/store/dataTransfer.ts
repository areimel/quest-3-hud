// Export / import / reset of the app's own preferences. The dialogs are the shared helpers in features/files.ts.
import { readFile, stat, writeFile } from "node:fs/promises";
import { brand } from "../../shared/brand";
import { pickOpenFile, pickSaveFile } from "../features/files";
import { getWindow } from "../window";
import { buildBundle, healBundle } from "./bundle";
import { getSettings, resetSettings, updateSettings } from "./settings";

const MAX_IMPORT_BYTES = 1024 * 1024;
const FILTERS = [{ name: "JSON", extensions: ["json"] }];

export async function exportData(): Promise<{ saved: boolean }> {
  const filePath = await pickSaveFile({
    title: "Export data", filters: FILTERS,
    defaultName: `${brand.packageName}-data-${new Date().toISOString().slice(0, 10)}.json`,
  });
  if (!filePath || !getWindow()) return { saved: false };
  await writeFile(filePath, JSON.stringify(buildBundle(getSettings()), null, 2));
  return { saved: true };
}

/** Applies only the settings the file contains. */
export async function importData(): Promise<{ imported: boolean }> {
  const path = await pickOpenFile({ title: "Import data", filters: FILTERS });
  if (!path || !getWindow()) return { imported: false };
  if ((await stat(path)).size > MAX_IMPORT_BYTES) throw new Error("That file is too large to be an export from this app.");
  let raw: unknown;
  try { raw = JSON.parse(await readFile(path, "utf8")); } catch { raw = null; }
  if (!getWindow()) return { imported: false };
  const bundle = healBundle(raw);
  if (!bundle) throw new Error(`That file is not an export from ${brand.name}.`);
  updateSettings(bundle.settings);
  return { imported: true };
}

export function resetData(): void {
  resetSettings();
}
