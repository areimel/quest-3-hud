import type { ModeSetting } from "../../shared/settings";

export interface Route { screen: string; itemId: string | null }

/** An unknown screen (a stale link) goes to the first one. */
export function resolveRoute(screen: string, itemId: string | undefined, screens: readonly { id: string }[]): Route {
  return screens.some((s) => s.id === screen)
    ? { screen, itemId: itemId ?? null }
    : { screen: screens[0].id, itemId: null };
}

/** `seq` goes up each time, also when the screen and item stay the same. */
export const nextRoute = (previous: Route & { seq: number }, screen: string, itemId: string | undefined, screens: readonly { id: string }[]): Route & { seq: number } =>
  ({ ...resolveRoute(screen, itemId, screens), seq: previous.seq + 1 });

/** dark -> light -> system -> dark. */
export function nextMode(mode: ModeSetting): ModeSetting {
  return mode === "dark" ? "light" : mode === "light" ? "system" : "dark";
}

export type ShellAction = { type: "go"; screen: string } | { type: "palette" } | { type: "cycle-mode" } | { type: "fullscreen" };

/** What a command id from the menu or the palette asks the shell to do; null for an unknown one. */
export function actionFor(commandId: string): ShellAction | null {
  if (commandId.startsWith("go.")) return { type: "go", screen: commandId.slice(3) };
  switch (commandId) {
    case "shell.settings": return { type: "go", screen: "settings" };
    case "shell.palette": return { type: "palette" };
    case "shell.cycleMode": return { type: "cycle-mode" };
    case "shell.fullscreen": return { type: "fullscreen" };
    default: return null;
  }
}
