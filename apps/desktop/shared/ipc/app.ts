import type { LinkKey } from "../brand";
import type { ScreenRef } from "../commands";
import type { MenuAction } from "../menuModel";
import { event, invoke } from "./define";

export interface AppInfo { version: string; platform: string; electron: string; chrome: string; node: string; isPackaged: boolean }
/** quest3hud://open/<screen>[/<itemId>]. The renderer checks `screen` against its registry. */
export interface DeepLink { screen: string; itemId?: string }
export interface WindowFrameState { maximized: boolean; fullscreen: boolean; focused: boolean }

export const appIpc = {
  "app:info": invoke<[], AppInfo>(),
  "app:ready": invoke<[], void>(),                       // main then flushes queued app:deep-link
  "app:deep-link": event<DeepLink>(),
  "menu:set-screens": invoke<[ScreenRef[]], void>(),     // the Go menu
  "menu:command": event<string>(),                       // command id
  "window:toggle-fullscreen": invoke<[], void>(),
  "window:run": invoke<[MenuAction], void>(),            // a menu action; reload and dev tools are refused when packaged
  "window:get-state": invoke<[], WindowFrameState>(),
  "window:state-changed": event<WindowFrameState>(),
  "log:write": invoke<[level: "info" | "warn" | "error", message: string], void>(),  // max 2 000 chars, 20/min
  "links:open": invoke<[LinkKey], void>(),
} as const;
