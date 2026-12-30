import { register as app } from "./app";
import { register as catalog } from "./catalog";
import { register as data } from "./data";
import { register as mcp } from "./mcp";
import { register as ops } from "./ops";
import { register as settings } from "./settings";

export function registerIpc(): void {
  for (const register of [app, catalog, data, ops, settings, mcp]) register();
}
