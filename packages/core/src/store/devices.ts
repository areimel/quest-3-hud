// The one paired headset (protocol 3). Its secret leaves only through `revealDeviceSecret`.
import { eq } from "drizzle-orm";
import type { PairedHeadset } from "../ops/context.ts";
import type { Database } from "./db.ts";
import { devices } from "./schema.ts";

export interface DeviceRecord extends PairedHeadset {
  pairedMs: number;
  lastSeenMs: number | null;
  /** When the two last synced; null until the first sync of this pairing. */
  lastSyncMs: number | null;
}

export interface DeviceStore {
  get(): Promise<DeviceRecord | null>;
  /** Replaces any earlier pairing. */
  save(headset: PairedHeadset & { secret: Uint8Array }): Promise<void>;
  /** For the link server's handshake and signature checks; null for an unknown headset. */
  revealDeviceSecret(deviceId: string): Promise<Uint8Array | null>;
  /** Records that the headset was heard from now, with its present name if given. */
  seen(deviceId: string, name?: string): Promise<void>;
  /** Records when a sync with the headset completed. */
  synced(deviceId: string, atMs: number): Promise<void>;
  remove(): Promise<void>;
}

export function createDeviceStore(database: Database, now: () => number): DeviceStore {
  const { orm } = database;
  return {
    get: () =>
      database.run(async () => {
        const rows = await orm
          .select({
            deviceId: devices.deviceId,
            name: devices.name,
            pairedMs: devices.pairedMs,
            lastSeenMs: devices.lastSeenMs,
            lastSyncMs: devices.lastSyncMs,
          })
          .from(devices);
        return rows[0] ?? null;
      }),
    save: ({ deviceId, name, secret }) =>
      database.transaction(async () => {
        await orm.delete(devices);
        await orm
          .insert(devices)
          .values({ deviceId, name, secret: Buffer.from(secret), pairedMs: now() });
      }),
    revealDeviceSecret: (deviceId) =>
      database.run(async () => {
        const rows = await orm
          .select({ secret: devices.secret })
          .from(devices)
          .where(eq(devices.deviceId, deviceId));
        return rows[0] ? new Uint8Array(rows[0].secret) : null;
      }),
    seen: (deviceId, name) =>
      database.run(async () => {
        await orm
          .update(devices)
          .set({ lastSeenMs: now(), ...(name === undefined ? {} : { name }) })
          .where(eq(devices.deviceId, deviceId));
      }),
    synced: (deviceId, atMs) =>
      database.run(async () => {
        await orm.update(devices).set({ lastSyncMs: atMs }).where(eq(devices.deviceId, deviceId));
      }),
    remove: () =>
      database.run(async () => {
        await orm.delete(devices);
      }),
  };
}
