import type { LinkStatus as ServiceLink } from "@quest3hud/core/ops/context";

/** The headset link as the UI shows it. "unknown" until the service has said. */
export type LinkStatus =
  | { state: "unknown" }
  | { state: "unpaired" }
  | { state: "offline" | "connected"; deviceName: string; lastSyncMs: number | null };

export function linkStatusOf(link: ServiceLink | null): LinkStatus {
  if (!link) return { state: "unknown" };
  if (!link.headset) return { state: "unpaired" };
  return { state: link.connected ? "connected" : "offline", deviceName: link.headset.name, lastSyncMs: link.lastSyncMs };
}
