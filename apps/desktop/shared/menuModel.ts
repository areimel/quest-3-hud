// Pure: the structure of the native menu, kept as data so it can be tested without electron.
import { SHELL_COMMANDS, goCommands, type CommandSpec, type ScreenRef } from "./commands";
import { brand, type LinkKey } from "./brand";

export const MENU_ACTIONS = ["undo", "redo", "cut", "copy", "paste", "selectAll", "reload", "forceReload", "toggleDevTools",
  "minimize", "toggleMaximize", "close", "quit", "about"] as const;
export type MenuAction = (typeof MENU_ACTIONS)[number];
export const DEV_ACTIONS: readonly MenuAction[] = ["reload", "forceReload", "toggleDevTools"];

export type MenuEntry =
  | { kind: "command"; command: CommandSpec }
  | { kind: "action"; action: MenuAction; label: string; accelerator?: string }
  | { kind: "link"; key: LinkKey; label: string }
  | { kind: "separator" };
export type MenuGroupId = "app" | "file" | "edit" | "view" | "go" | "window" | "help";
export interface MenuGroup { id: MenuGroupId; label: string; entries: MenuEntry[] }

const ACTION_INFO: Record<MenuAction, [label: string, accelerator?: string]> = {
  undo: ["Undo", "CmdOrCtrl+Z"],
  redo: ["Redo", "CmdOrCtrl+Shift+Z"],
  cut: ["Cut", "CmdOrCtrl+X"],
  copy: ["Copy", "CmdOrCtrl+C"],
  paste: ["Paste", "CmdOrCtrl+V"],
  selectAll: ["Select all", "CmdOrCtrl+A"],
  reload: ["Reload", "CmdOrCtrl+R"],
  forceReload: ["Force reload", "CmdOrCtrl+Shift+R"],
  toggleDevTools: ["Toggle developer tools", "CmdOrCtrl+Shift+I"],
  minimize: ["Minimize", "CmdOrCtrl+M"],
  toggleMaximize: ["Maximize"],
  close: ["Close window", "CmdOrCtrl+W"],
  quit: ["Quit", "CmdOrCtrl+Q"],
  about: [`About ${brand.name}`],
};

const LINK_ITEMS: ReadonlyArray<[LinkKey, string]> = [["issues", "Report an issue"], ["source", "Source code"]];

const SEP: MenuEntry = { kind: "separator" };
const action = (a: MenuAction): MenuEntry => {
  const [label, accelerator] = ACTION_INFO[a];
  return { kind: "action", action: a, label, ...(accelerator ? { accelerator } : {}) };
};
const command = (command: CommandSpec): MenuEntry => ({ kind: "command", command });
/** Entries with a separator between the non-empty sections. */
const sections = (...parts: MenuEntry[][]): MenuEntry[] =>
  parts.filter((p) => p.length).flatMap((p, i) => (i ? [SEP, ...p] : p));

export function buildMenuModel(env: { mac: boolean; dev: boolean; screens: readonly ScreenRef[] }): MenuGroup[] {
  const { mac, dev, screens } = env;
  const shell = (g: string): MenuEntry[] => SHELL_COMMANDS.filter((c) => c.group === g).map(command);
  const groups: MenuGroup[] = [];
  if (mac) groups.push({ id: "app", label: brand.name, entries: [action("about"), SEP, action("quit")] });
  groups.push(
    { id: "file", label: "File", entries: sections(shell("File"), [action(mac ? "close" : "quit")]) },
    { id: "edit", label: "Edit", entries: sections(
      [action("undo"), action("redo")], [action("cut"), action("copy"), action("paste")], [action("selectAll")]) },
    { id: "view", label: "View", entries: sections(shell("View"), dev ? DEV_ACTIONS.map(action) : []) },
    { id: "go", label: "Go", entries: goCommands(screens).map(command) },
    // Off Mac "Close window" stays in this group only, so its accelerator is registered once.
    { id: "window", label: "Window", entries: [action("minimize"), action("toggleMaximize"), ...(mac ? [] : [action("close")])] },
    { id: "help", label: "Help", entries: sections(
      LINK_ITEMS.map(([key, label]): MenuEntry => ({ kind: "link", key, label })), mac ? [] : [action("about")]) },
  );
  return groups;
}
