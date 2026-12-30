import type { AppBridge } from "../shared/ipc/bridge";

declare global {
  /** Injected by vite.config.ts `define` from package.json. */
  const __APP_VERSION__: string;
  interface Window {
    app: AppBridge;
  }
}

export {};
