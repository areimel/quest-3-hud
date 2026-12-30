import { dialog } from "electron";
import { existsSync } from "node:fs";
import type { CatalogExportReply } from "../../shared/ipc/catalog";
import { service } from "../service/companion";
import { getWindow } from "../window";
import { exportCatalog } from "./catalogExportCore";
import { log } from "./logger";

async function pickFolder(): Promise<string | null> {
  const parent = getWindow();
  const opts = { title: "Export scans to", buttonLabel: "Export here", properties: ["openDirectory" as const, "createDirectory" as const] };
  const r = parent ? await dialog.showOpenDialog(parent, opts) : await dialog.showOpenDialog(opts);
  return r.canceled ? null : (r.filePaths[0] ?? null);
}

export function runCatalogExport(ids: string[] | null): Promise<CatalogExportReply> {
  return exportCatalog(ids, {
    pickFolder,
    exists: existsSync,
    now: () => new Date(),
    async run(input) {
      const client = await service.client();
      try {
        return (await client.invoke("catalog.export", input)).output;
      } catch (error) {
        log.warn("catalog", "The export failed", error);
        throw error;
      }
    },
  });
}
