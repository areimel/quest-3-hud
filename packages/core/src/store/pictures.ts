// Scan pictures: `<scanId>.jpg` files in one folder, with size and hash in the database.
import { createHash } from "node:crypto";
import { mkdirSync } from "node:fs";
import { readFile, rename, rm, stat, writeFile } from "node:fs/promises";
import { join, resolve } from "node:path";
import { eq } from "drizzle-orm";
import { protocol } from "@quest3hud/schema/contract";
import { isSafeId } from "@quest3hud/schema/ids";
import type { PictureStore } from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";
import type { Database } from "./db.ts";
import { pictures } from "./schema.ts";

export interface PictureInfo {
  sha256: string;
  bytes: number;
}

export interface FilePictureStore extends PictureStore {
  /** Stores a JPEG; throws OpError `invalid` for a bad id, size or content. */
  write(scanId: string, data: Uint8Array): Promise<PictureInfo>;
  /** Null when the PC does not have the picture. */
  info(scanId: string): Promise<PictureInfo | null>;
}

const JPEG_START = [0xff, 0xd8, 0xff];

export function createPictureStore(
  database: Database,
  folder: string,
  now: () => number,
): FilePictureStore {
  const { orm } = database;
  const root = resolve(folder);
  mkdirSync(root, { recursive: true, mode: 0o700 });
  // Every path is built here, from a checked id; the stored file name is never trusted.
  const fileName = (scanId: string) => `${scanId}.jpg`;
  const fileOf = (scanId: string) => join(root, fileName(scanId));

  const info = async (scanId: string): Promise<PictureInfo | null> => {
    if (!isSafeId(scanId)) return null;
    const rows = await database.run(async () =>
      orm
        .select({ sha256: pictures.sha256, bytes: pictures.bytes })
        .from(pictures)
        .where(eq(pictures.scanId, scanId)),
    );
    if (!rows[0]) return null;
    const file = await stat(fileOf(scanId)).catch(() => null);
    return file?.isFile() ? rows[0] : null;
  };

  return {
    info,
    path: async (scanId) => ((await info(scanId)) ? fileOf(scanId) : null),
    read: async (scanId) =>
      (await info(scanId)) ? new Uint8Array(await readFile(fileOf(scanId))) : null,

    async write(scanId, data) {
      if (!isSafeId(scanId)) throw new OpError("invalid", "Not a usable scan id.");
      if (data.length > protocol.maxPictureBytes) {
        throw new OpError("invalid", "The picture is too large.");
      }
      if (!JPEG_START.every((byte, i) => data[i] === byte)) {
        throw new OpError("invalid", "The picture is not a JPEG.");
      }
      const written = { sha256: createHash("sha256").update(data).digest("hex"), bytes: data.length };
      const partial = `${fileOf(scanId)}.part`;
      await writeFile(partial, data, { mode: 0o600 });
      await rename(partial, fileOf(scanId));
      const row = { scanId, fileName: fileName(scanId), ...written, updatedMs: now() };
      await database.run(async () => {
        await orm.insert(pictures).values(row).onConflictDoUpdate({ target: pictures.scanId, set: row });
      });
      return written;
    },

    async remove(scanId) {
      if (!isSafeId(scanId)) return;
      await database.run(async () => {
        await orm.delete(pictures).where(eq(pictures.scanId, scanId));
      });
      await rm(fileOf(scanId), { force: true });
    },
  };
}
