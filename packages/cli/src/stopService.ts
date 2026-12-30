// `hud service stop`: asks a headless host to close, over the socket's handover frame.
import { setTimeout as sleep } from "node:timers/promises";

import { OpError } from "@quest3hud/core/ops/errors";

import type { CliDeps } from "./cli.ts";

/** False when nothing was running. Returns once the host no longer answers. */
export async function stopService(find: CliDeps["find"], timeoutMs = 5000): Promise<boolean> {
  const found = await find();
  if (!found) return false;
  try {
    // A host that goes away while being asked counts as agreeing.
    if (!(await found.client.requestHandover().catch(() => true))) {
      throw new OpError(
        "conflict",
        "The desktop app is running the HUD service. Quit the app to stop it.",
      );
    }
  } finally {
    await found.client.close();
  }
  const deadline = Date.now() + timeoutMs;
  for (let left = await find(); left; left = await find()) {
    await left.client.close();
    if (Date.now() >= deadline) {
      throw new OpError("unavailable", "The HUD service did not stop in time.");
    }
    await sleep(50);
  }
  return true;
}
