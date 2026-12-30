import { useEffect, useSyncExternalStore } from "react";
import { resolveMode, type ResolvedMode } from "../../shared/settings";
import { useSetting, useSettingsLoaded } from "./useSettings";

const query = (): MediaQueryList => window.matchMedia("(prefers-color-scheme: dark)");
const subscribe = (cb: () => void): (() => void) => {
  const q = query();
  q.addEventListener("change", cb);
  return () => q.removeEventListener("change", cb);
};

/** Keeps `.dark` on <html> in step with the saved mode and the OS. Returns the mode in force. */
export function useTheme(): ResolvedMode {
  const [mode] = useSetting("mode");
  const loaded = useSettingsLoaded();
  const systemDark = useSyncExternalStore(subscribe, () => query().matches);
  const resolved = loaded ? resolveMode(mode, systemDark) : window.app.initialMode;
  useEffect(() => { document.documentElement.classList.toggle("dark", resolved === "dark"); }, [resolved]);
  return resolved;
}
