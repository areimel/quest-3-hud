import { Menu, app } from "electron";
import type { ScreenRef } from "../shared/commands";
import { emit } from "./ipc/handle";
import { openLink, setAboutPanel } from "./features/links";
import { buildTemplate } from "./menuTemplate";

// The native menu is generated: shell commands from shared/commands.ts and the Go menu from the screen list the
// renderer sends with menu:set-screens (checked by sanitizeScreens in the handler). Hidden off Mac, accelerators live.
let screens: ScreenRef[] = [];
let built = false;

export function buildMenu(): void {
  if (!built) { built = true; setAboutPanel(); }
  Menu.setApplicationMenu(Menu.buildFromTemplate(buildTemplate({
    mac: process.platform === "darwin",
    dev: !app.isPackaged,
    screens,
    send: (id) => emit("menu:command", id),
    openLink,
  })));
}

/** `next` is already sanitised (ipc/app.ts). Skips the rebuild when nothing changed. */
export function setMenuScreens(next: ScreenRef[]): void {
  if (JSON.stringify(next) === JSON.stringify(screens)) return;
  screens = next;
  buildMenu();
}
