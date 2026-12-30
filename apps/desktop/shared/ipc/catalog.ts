import type { OpErrorShape } from "@quest3hud/core/ops/errors";
import { invoke } from "./define";

export interface CatalogExport { directory: string; scanCount: number; pictureCount: number }
/** `output` is null when the folder dialog was cancelled. */
export type CatalogExportReply = { ok: true; output: CatalogExport | null } | { ok: false; error: OpErrorShape };

export const catalogIpc = {
  /** Folder dialog in main, then `catalog.export` into a new subfolder of the chosen one. null ids: every scan. */
  "catalog:export": invoke<[ids: string[] | null], CatalogExportReply>(),
} as const;
