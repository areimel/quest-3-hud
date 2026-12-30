import { useCallback, useEffect, useState } from "react";
import { useAppEvent } from "../hooks/useAppEvent";
import { useSetting } from "../hooks/useSettings";
import { SCREENS } from "../screens/registry";
import { fire } from "./ipcSafe";
import { actionFor, nextMode, nextRoute } from "./shellModel";

/** Route and palette state, wired to the three inputs: clicks, native menu commands and deep links. */
export function useShell() {
  const [route, setRoute] = useState({ screen: SCREENS[0].id, itemId: null as string | null, seq: 0 });
  const [paletteOpen, setPaletteOpen] = useState(false);
  const [mode, setMode] = useSetting("mode");

  const navigate = useCallback((screen: string, itemId?: string) => setRoute((previous) => nextRoute(previous, screen, itemId, SCREENS)), []);

  const run = useCallback((commandId: string) => {
    const action = actionFor(commandId);
    if (!action) return;
    if (action.type === "go") navigate(action.screen);
    else if (action.type === "palette") setPaletteOpen((v) => !v);
    else if (action.type === "cycle-mode") setMode(nextMode(mode));
    else fire(() => window.app.invoke("window:toggle-fullscreen"), "Toggling fullscreen");
  }, [navigate, mode, setMode]);

  useAppEvent("menu:command", run);
  useAppEvent("app:deep-link", (link) => navigate(link.screen, link.itemId));

  // Subscribe first (above), then tell main the screens for its Go menu and that links can be flushed.
  useEffect(() => {
    fire(() => window.app.invoke("menu:set-screens", SCREENS.map(({ id, label }) => ({ id, label }))), "Updating the menu");
    fire(() => window.app.invoke("app:ready"), "Announcing the window");
  }, []);

  return { route, navigate, run, paletteOpen, setPaletteOpen };
}
