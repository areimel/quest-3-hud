/**
 * The one table of shell commands. The native menu (electron/menuTemplate.ts) registers the accelerators and
 * sends `menu:command`; the command palette lists the same entries. Never hard-code a shortcut hint elsewhere.
 */
export interface CommandSpec {
  id: string;                 // "shell.palette" | "go.notes"
  label: string;              // sentence case
  group: string;              // heading in the menu and palette
  accelerator?: string;       // handled by the native menu
  palette?: boolean;          // in the command palette (default true)
}
export const SHELL_COMMANDS: readonly CommandSpec[] = [
  { id: "shell.settings", label: "App settings", group: "File", accelerator: "CmdOrCtrl+," },
  { id: "shell.palette", label: "Command palette", group: "View", accelerator: "CmdOrCtrl+K", palette: false },
  { id: "shell.cycleMode", label: "Switch light or dark mode", group: "View", accelerator: "CmdOrCtrl+Shift+L" },
  { id: "shell.fullscreen", label: "Fullscreen", group: "View", accelerator: "F11" },
];

/** A screen as the menu knows it. */
export interface ScreenRef { id: string; label: string }

/** "go.<id>" commands, CmdOrCtrl+1..9 by registry order. */
export function goCommands(screens: readonly ScreenRef[]): CommandSpec[] {
  return screens.map((s, i) => ({
    id: `go.${s.id}`, label: `Go to ${s.label}`, group: "Go",
    ...(i < 9 ? { accelerator: `CmdOrCtrl+${i + 1}` } : {}),
  }));
}

const MODS: Record<string, [string, string]> = { CmdOrCtrl: ["Ctrl", "⌘"], Shift: ["Shift", "⇧"], Alt: ["Alt", "⌥"] };

/** Human label for an accelerator: "CmdOrCtrl+K" -> "Ctrl+K" / "⌘K". */
export function formatKey(key: string, mac: boolean): string {
  const parts = key.split("+");
  const main = parts.pop() ?? "";
  const i = mac ? 1 : 0;
  return [...parts.map((m) => MODS[m]?.[i] ?? m), main].join(mac ? "" : "+");
}
