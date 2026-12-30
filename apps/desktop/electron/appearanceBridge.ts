// The app's `mode` and the service's `appearance` (changed by the CLI, MCP and the assistant) are one
// setting, and main keeps them equal. No electron import, so tests can run it with a fake client.
import type { ServiceClient } from "@quest3hud/core/service/client";
import type { ModeSetting } from "../shared/settings";

export interface AppearanceBridgeDeps {
  getMode(): ModeSetting;
  setMode(mode: ModeSetting): void;
  onModeChanged(listener: (mode: ModeSetting) => void): void;
  service: { client(): Promise<ServiceClient> };
  /** Every successful connection, a Retry after "unavailable" included. */
  onServiceReady?(listener: () => void): void;
  warn(message: string, error: unknown): void;
}

export function startAppearanceBridge({ getMode, setMode, onModeChanged, service, onServiceReady, warn }: AppearanceBridgeDeps): void {
  let client: ServiceClient | null = null;
  let mode = getMode();                       // the app's mode as last handled here
  let known: ModeSetting | null = null;       // the service's appearance as last read or written
  let pendingWrites = 0;
  let queue: Promise<void> = Promise.resolve();

  /** One at a time, so a read cannot land between a change and its write. */
  function run(task: (current: ServiceClient) => Promise<void>): void {
    const current = client;
    if (!current) return;
    queue = queue.then(async () => {
      if (current !== client) return;
      try { await task(current); } catch (e) { warn("Could not sync the appearance with the service", e); }
    });
  }

  function write(): void {
    if (!client) return;
    pendingWrites++;
    run(async (current) => {
      try {
        await current.invoke("settings.set", { appearance: mode });
        known = mode;
      } finally {
        pendingWrites--;
      }
    });
  }

  function read(): void {
    run(async (current) => {
      const { output } = await current.invoke("settings.get");
      const next = (output as { appearance: ModeSetting }).appearance;
      // Our own write coming back, or a change to another setting. A newer choice in the app wins.
      if (next === known || pendingWrites > 0) return;
      known = next;
      if (next === mode) return;
      mode = next;                            // first, so setMode's own notification is not written back
      setMode(next);
    });
  }

  // Follows the first connection, reconnects (onClose) and, through onServiceReady, a Retry after "unavailable".
  function attach(): void {
    service.client().then((next) => {
      if (next === client) return;
      client = next;
      known = null;
      pendingWrites = 0;
      queue = Promise.resolve();
      next.onClose(attach);                   // runs after the service's own handler has begun to reconnect
      next.onMutation((name) => { if (next === client && name === "settings.set") read(); });
      write();                                // on a new connection the app's mode wins
    }, () => {});                             // unavailable: the service already says so
  }

  onModeChanged((next) => {
    if (next === mode) return;
    mode = next;
    write();
    attach();
  });
  onServiceReady?.(attach);
  attach();
}
