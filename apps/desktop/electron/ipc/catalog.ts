import { runCatalogExport } from "../features/catalogExport";
import { exportIds } from "../features/catalogExportCore";
import { handle } from "./handle";
import { v } from "./validate";

export function register(): void {
  handle("catalog:export", v.args(exportIds), (ids) => runCatalogExport(ids));
}
