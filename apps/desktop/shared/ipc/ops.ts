import type { ChangeEvent, LinkStatus, OpEvent } from "@quest3hud/core/ops/context";
import type { OpErrorShape } from "@quest3hud/core/ops/errors";
import type { OpDescription } from "@quest3hud/core/ops/types";
import { event, invoke } from "./define";

export type OpReply = { ok: true; output: unknown } | { ok: false; error: OpErrorShape };

export interface ServiceState {
  state: "starting" | "ready" | "unavailable";
  /** "client" means another process hosts the service; it cannot read keys saved by this app. */
  serviceRole: "host" | "client" | null;
  /** False when AI keys can only come from environment variables. */
  canStoreKeys: boolean;
  /** Why the service is unavailable, ready to show. */
  reason: string | null;
}

export interface OpsStatus {
  service: ServiceState;
  /** Null until the service has reported it. */
  link: LinkStatus | null;
}

export const opsIpc = {
  /** `callId` ties streamed `ops:event`s to this call. Failures come back as `ok: false`. */
  "ops:invoke": invoke<[name: unknown, input: unknown, callId: unknown], OpReply>(),
  /** The operations the desktop offers; empty while the service is unavailable. */
  "ops:describe": invoke<[], OpDescription[]>(),
  "ops:status": invoke<[], OpsStatus>(),
  /** Tries to start or join the service again. */
  "ops:retry": invoke<[], ServiceState>(),
  "ops:changed": event<ChangeEvent>(),
  "ops:mutated": event<{ name: string }>(),
  "ops:link-status": event<LinkStatus>(),
  "ops:event": event<{ callId: string; event: OpEvent }>(),
  "ops:service": event<ServiceState>(),
} as const;
