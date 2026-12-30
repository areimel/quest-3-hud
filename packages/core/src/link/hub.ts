// The one paired headset and its one live link: who is connected, what the sync engine reports,
// and everything that changes either.
import { CLOSE_CODES, limits } from "@quest3hud/schema/contract";
import { constantTimeEqual } from "@quest3hud/schema/link/crypto";
import { flat } from "@quest3hud/schema/text";
import type { DocumentStore, LinkStatus, Logger, PairedHeadset } from "../ops/context.ts";
import type { DeviceRecord, DeviceStore } from "../store/devices.ts";
import type { LinkConnection, LinkPeerHandler } from "./connection.ts";
import type { Peer } from "./handshake.ts";
import { createQueue } from "./queue.ts";
import type { LinkSessionDeps, LinkSyncSession, LinkSyncStatus, ScanPictureFiles } from "./seams.ts";

export interface HubDeps<D extends DocumentStore, P extends ScanPictureFiles> {
  devices: DeviceStore;
  documents: D;
  pictures: P;
  now(): number;
  log: Logger;
  createSession(deps: LinkSessionDeps<D, P>): LinkSyncSession;
  /** The port and any problem with it, for `status`. */
  listener(): { port: number; problem: string | null };
}

interface LiveLink {
  deviceId: string;
  connection: LinkConnection;
  session: LinkSyncSession | null;
  /** The sync time this link last wrote to the store. */
  lastSyncMs: number | null;
}

export function createHub<D extends DocumentStore, P extends ScanPictureFiles>(deps: HubDeps<D, P>) {
  const { devices, log } = deps;
  const listeners = new Set<(status: LinkStatus) => void>();
  const changes = createQueue();
  const emissions = createQueue();
  let live: LiveLink | null = null;
  let rejected: LinkStatus["rejected"] = [];

  const identity = (record: DeviceRecord | null): PairedHeadset | null =>
    record ? { deviceId: record.deviceId, name: record.name } : null;
  const headset = async () => identity(await devices.get());

  async function status(): Promise<LinkStatus> {
    const record = await devices.get();
    const { port, problem } = deps.listener();
    return {
      connected: live !== null,
      headset: identity(record),
      port,
      lastSyncMs: record?.lastSyncMs ?? null,
      rejected: [...rejected],
      ...(problem ? { problem } : {}),
    };
  }

  function changed(): void {
    if (listeners.size === 0) return;
    void emissions(async () => {
      const now = await status();
      for (const listener of listeners) listener(now);
    }).catch(() => log.warn("The link status could not be reported"));
  }

  /** Ends a link's session and socket. Safe for a link that already ended. */
  function drop(link: LiveLink | null, code: number): void {
    if (!link) return;
    if (live === link) live = null;
    link.session?.dispose();
    link.session = null;
    link.connection.close(code);
    changed();
  }

  /** Whether the stored pairing is still the one this peer proved. */
  async function samePairing({ deviceId, deviceSecret }: Peer): Promise<boolean> {
    const stored = await devices.revealDeviceSecret(deviceId);
    return stored !== null && constantTimeEqual(stored, deviceSecret);
  }

  function unpairLive(): void {
    live?.connection.send({ type: "unpair" });
    drop(live, CLOSE_CODES.unpaired);
  }

  // A session starts with nothing to report, so what the last link said stands until the new one
  // has synced or has something of its own.
  function onSyncStatus(link: LiveLink, report: LinkSyncStatus): void {
    if (live !== link) return;
    // Stored, so that it outlives the app. Reports that only repeat the time are not written.
    if (report.lastSyncMs !== null && report.lastSyncMs !== link.lastSyncMs) {
      link.lastSyncMs = report.lastSyncMs;
      // Queued ahead of the read in `changed`, so the status below already has it.
      void devices
        .synced(link.deviceId, report.lastSyncMs)
        .catch(() => log.warn("The time of the last sync could not be saved"));
    }
    if (report.phase === "live" || report.rejected.length) rejected = [...report.rejected];
    changed();
  }

  async function activate(
    peer: Peer,
    connection: LinkConnection,
    sendWelcome: () => void,
  ): Promise<LinkPeerHandler> {
    return changes(async () => {
      const { deviceId, mode } = peer;
      const name = flat(peer.deviceName, limits.deviceNameMaxLength) || "Headset";
      // The proof was checked before this turn in the queue. If the headset was forgotten or paired
      // again in between, the secret it proved is no longer the stored one, and it must not get in.
      if (mode === "resume" && !(await samePairing(peer))) {
        connection.fail("unknown-device");
        const refused: LinkPeerHandler = { receive: async () => {}, closed: () => {} };
        return refused;
      }
      if (live && live.deviceId !== deviceId) unpairLive();
      else drop(live, CLOSE_CODES.replaced);

      // Saved before `welcome` (3.4).
      if (mode === "resume") {
        await devices.seen(deviceId, name);
      } else {
        await devices.save({ deviceId, name, secret: peer.deviceSecret });
        rejected = [];
      }

      const link: LiveLink = { deviceId, connection, session: null, lastSyncMs: null };
      live = link;
      sendWelcome();
      link.session = deps.createSession({
        store: deps.documents,
        pictures: deps.pictures,
        now: deps.now,
        send: (message) => {
          if (live === link) connection.send(message);
        },
        close: (code, reason) => {
          if (live === link) connection.close(code, reason);
        },
        log,
        headsetId: deviceId,
        onStatus: (report) => onSyncStatus(link, report),
        // Forget on this side too (3.5), also when this link has ended in the meantime; a link
        // of an earlier pairing leaves the newer one alone.
        onUnpair: () =>
          changes(async () => {
            if (!(await samePairing(peer))) return;
            await devices.remove();
            rejected = [];
            changed();
          }),
      });
      link.session.start();
      log.info("The headset connected", { mode, deviceId });
      changed();

      return {
        async receive(message) {
          if (live === link) await link.session?.receive(message);
        },
        closed() {
          if (live !== link) return;
          log.info("The headset disconnected", { deviceId });
          drop(link, CLOSE_CODES.normal);
        },
      };
    });
  }

  return {
    activate,
    headset,
    status,
    changed,
    disconnect: () => drop(live, CLOSE_CODES.normal),
    forget: () =>
      changes(async () => {
        // The record goes first, so nothing can resume while the live link is being told.
        await devices.remove();
        unpairLive();
        rejected = [];
        changed();
      }),
    onStatus(listener: (status: LinkStatus) => void): () => void {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
  };
}

export type Hub = ReturnType<typeof createHub>;
