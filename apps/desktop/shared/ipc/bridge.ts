import type { ResolvedMode } from "../settings";
import type { ArgsOf, EventChannel, InvokeChannel, PayloadOf, ResultOf } from "./index";

/** `window.app`. Declared in renderer/global.d.ts, implemented by electron/preload.ts. */
export interface AppBridge {
  invoke<C extends InvokeChannel>(channel: C, ...args: ArgsOf<C>): Promise<ResultOf<C>>;
  on<E extends EventChannel>(event: E, cb: (payload: PayloadOf<E>) => void): () => void;
  platform: "linux" | "darwin" | "win32";
  /** Resolved at window creation (argv `--app-mode=<light|dark>`), so the first paint is right. */
  initialMode: ResolvedMode;
}
