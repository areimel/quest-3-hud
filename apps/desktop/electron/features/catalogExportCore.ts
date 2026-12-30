// Pure part of catalogExport.ts (no electron import, so tests can load it).
import { limits } from "@quest3hud/schema/contract";
import { isSafeId } from "@quest3hud/schema/ids";
import { OpError } from "@quest3hud/core/ops/errors";
import { join } from "node:path";
import type { CatalogExport, CatalogExportReply } from "../../shared/ipc/catalog";
import { IpcArgError, v } from "../ipc/validate";

export const MAX_EXPORT_IDS = limits.scanCatalog.maxEntries;

/** null (every scan) or one to MAX_EXPORT_IDS safe scan ids. */
export const exportIds = v.nullable((x: unknown, at: string): string[] => {
  if (!Array.isArray(x) || x.length === 0 || x.length > MAX_EXPORT_IDS) throw new IpcArgError(at, `1 to ${MAX_EXPORT_IDS} scan ids`);
  if (!x.every((id): id is string => typeof id === "string" && isSafeId(id))) throw new IpcArgError(at, "scan ids");
  return x;
});

/** `quest3hud-scans-2026-03-07`, then `-2`, `-3`… The date is the local one. */
export function exportFolderName(date: Date, attempt: number): string {
  const two = (n: number) => String(n).padStart(2, "0");
  const day = `${date.getFullYear()}-${two(date.getMonth() + 1)}-${two(date.getDate())}`;
  return `quest3hud-scans-${day}${attempt > 1 ? `-${attempt}` : ""}`;
}

/** The first of those names that nothing in `parent` has yet. */
export function freeFolder(parent: string, date: Date, exists: (path: string) => boolean): string {
  for (let attempt = 1; attempt <= 1000; attempt++) {
    const path = join(parent, exportFolderName(date, attempt));
    if (!exists(path)) return path;
  }
  throw new OpError("refused", "That folder already holds too many exports from today.");
}

export interface ExportSteps {
  /** The chosen folder, or null when the person cancelled. */
  pickFolder(): Promise<string | null>;
  exists(path: string): boolean;
  now(): Date;
  run(input: { directory: string; ids?: string[] }): Promise<CatalogExport>;
}

export async function exportCatalog(ids: string[] | null, steps: ExportSteps): Promise<CatalogExportReply> {
  try {
    const parent = await steps.pickFolder();
    if (parent === null) return { ok: true, output: null };
    const directory = freeFolder(parent, steps.now(), steps.exists);
    const done = await steps.run({ directory, ...(ids ? { ids } : {}) });
    const { scanCount, pictureCount } = done;
    return { ok: true, output: { directory: done.directory, scanCount, pictureCount } };
  } catch (error) {
    const known = error instanceof OpError ? error : new OpError("unavailable", "The export failed. See the log.");
    return { ok: false, error: known.toShape() };
  }
}
