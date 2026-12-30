// Pure: builds the native menu template from the menu model. Imports electron types only, so tests can load it.
import type { MenuItemConstructorOptions } from "electron";
import type { ScreenRef } from "../shared/commands";
import type { LinkKey } from "../shared/brand";
import { buildMenuModel, type MenuAction, type MenuEntry, type MenuGroupId } from "../shared/menuModel";
import { IpcArgError } from "./ipc/validate";

export const MAX_SCREENS = 20;
export const MAX_LABEL = 60;
const SCREEN_ID = /^[a-z][a-z0-9-]{0,31}$/;
const isRecord = (x: unknown): x is Record<string, unknown> => typeof x === "object" && x !== null && !Array.isArray(x);
const label = (x: unknown): string | null =>
  typeof x === "string" && x.trim() !== "" && x.length <= MAX_LABEL && !/[\u0000-\u001f\u007f]/.test(x) ? x : null;

/**
 * Validates the renderer's menu:set-screens. Not a list throws; bad items are dropped and the count is capped,
 * so a confused renderer can shrink the menu but never put odd text into it.
 */
export function sanitizeScreens(raw: unknown, at = "#1"): ScreenRef[] {
  if (!Array.isArray(raw)) throw new IpcArgError(at, "a list of screens");
  const out: ScreenRef[] = [];
  for (const s of raw.slice(0, MAX_SCREENS)) {
    if (!isRecord(s) || typeof s.id !== "string" || !SCREEN_ID.test(s.id)) continue;
    const text = label(s.label);
    if (text) out.push({ id: s.id, label: text });
  }
  return out;
}

export interface MenuEnv {
  mac: boolean;
  dev: boolean;
  screens: readonly ScreenRef[];
  send(commandId: string): void;
  openLink(key: LinkKey): void;
}

const ROLE: Record<MenuAction, MenuItemConstructorOptions["role"] | null> = {
  undo: "undo", redo: "redo", cut: "cut", copy: "copy", paste: "paste", selectAll: "selectAll",
  reload: "reload", forceReload: "forceReload", toggleDevTools: "toggleDevTools",
  minimize: "minimize", close: "close", quit: "quit", about: "about",
  // No maximize role off Mac, and the native menu is hidden there; Mac gets windowMenu.
  toggleMaximize: null,
};
const MAC_ROLE: Partial<Record<MenuGroupId, "appMenu" | "editMenu" | "windowMenu">> = { app: "appMenu", edit: "editMenu", window: "windowMenu" };

function mapEntry(e: MenuEntry, env: MenuEnv): MenuItemConstructorOptions | null {
  switch (e.kind) {
    case "separator": return { type: "separator" };
    case "link": return { label: e.label, click: () => env.openLink(e.key) };
    case "command": return {
      label: e.command.label, click: () => env.send(e.command.id),
      ...(e.command.accelerator ? { accelerator: e.command.accelerator } : {}),
    };
    case "action": {
      const role = ROLE[e.action];
      if (!role) return null;
      return { role, label: e.label, ...(e.accelerator ? { accelerator: e.accelerator } : {}) };
    }
  }
}

export function buildTemplate(env: MenuEnv): MenuItemConstructorOptions[] {
  return buildMenuModel(env).map((g): MenuItemConstructorOptions => {
    const macRole = env.mac ? MAC_ROLE[g.id] : undefined;
    if (macRole) return { role: macRole };
    const submenu = g.entries.map((e) => mapEntry(e, env)).filter((o): o is MenuItemConstructorOptions => o !== null);
    return g.id === "help" ? { label: g.label, role: "help", submenu } : { label: g.label, submenu };
  });
}
