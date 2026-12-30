import { lazy, type ComponentType, type LazyExoticComponent } from "react";
import { Bot, Glasses, LayoutDashboard, NotebookPen, ScanSearch, Settings, SlidersHorizontal, Timer, type LucideIcon } from "lucide-react";
import type { ScreenProps } from "./types";

export interface ScreenDefinition {
  id: string;          // ^[a-z][a-z0-9-]*$, also the deep-link name
  label: string;
  icon: LucideIcon;
  component: LazyExoticComponent<ComponentType<ScreenProps>>;
  placement?: "footer";
}

/** The one list of screens: sidebar, router, palette and Go menu read it. Order is Ctrl+1..9. The first is the start screen. */
export const SCREENS: readonly ScreenDefinition[] = [
  { id: "headset", label: "Headset", icon: Glasses, component: lazy(() => import("./headset/HeadsetScreen")) },
  { id: "profiles", label: "Profiles", icon: LayoutDashboard, component: lazy(() => import("./profiles/ProfilesScreen")) },
  { id: "notes", label: "Notes", icon: NotebookPen, component: lazy(() => import("./notes/NotesScreen")) },
  { id: "timer", label: "Timer", icon: Timer, component: lazy(() => import("./timer/TimerScreen")) },
  { id: "hud", label: "HUD settings", icon: SlidersHorizontal, component: lazy(() => import("./hud/HudScreen")) },
  { id: "catalog", label: "Catalog", icon: ScanSearch, component: lazy(() => import("./catalog/CatalogScreen")) },
  { id: "assistant", label: "Assistant", icon: Bot, component: lazy(() => import("./assistant/AssistantScreen")) },
  { id: "settings", label: "App settings", icon: Settings, component: lazy(() => import("./settings/SettingsScreen")), placement: "footer" },
];
