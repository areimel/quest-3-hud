// Opens everything the companion keeps under one data folder.
import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { eq } from "drizzle-orm";
import { defaultDocuments } from "@quest3hud/schema/documents/kinds";
import { newDeviceId } from "@quest3hud/schema/ids";
import { PC_UNTOUCHED_REVISION } from "@quest3hud/schema/link/revisions";
import type { DocumentId, SettingsStore } from "../ops/context.ts";
import { createChatStore } from "./chat.ts";
import type { ChatStore } from "./chat.ts";
import { openDatabase } from "./db.ts";
import type { Database } from "./db.ts";
import { createDeviceStore } from "./devices.ts";
import type { DeviceStore } from "./devices.ts";
import { writeEntry } from "./documentRows.ts";
import { canonicalJson, createDocumentStore } from "./documents.ts";
import type { SqliteDocumentStore } from "./documents.ts";
import { createPictureStore } from "./pictures.ts";
import type { FilePictureStore } from "./pictures.ts";
import { meta } from "./schema.ts";
import { DatabaseSecretStore, EnvironmentSecretStore } from "./secrets.ts";
import type { SecretCipher } from "./secrets.ts";
import { createSettingsStore } from "./settings.ts";

export const DATABASE_FILE = "companion.db";
export const PICTURE_FOLDER = "pictures";

export interface OpenStoreOptions {
  dataDir: string;
  /** The PC's id if the store has none yet; a random one otherwise. */
  deviceId?: string;
  /** Null when the host cannot encrypt; keys then come from the environment. */
  cipher: SecretCipher | null;
  now(): number;
  env?: Readonly<Record<string, string | undefined>>;
}

export interface Store {
  documents: SqliteDocumentStore;
  pictures: FilePictureStore;
  settings: SettingsStore;
  secrets: DatabaseSecretStore | EnvironmentSecretStore;
  chat: ChatStore;
  devices: DeviceStore;
  deviceId: string;
  /** Set when the database was unreadable, moved here and replaced by a fresh one. */
  movedAside: string | null;
  close(): Promise<void>;
}

/** Makes the device id and the untouched documents on first open, in one transaction. */
function initialise(database: Database, options: OpenStoreOptions): Promise<string> {
  const { orm } = database;
  return database.transaction(async () => {
    const stored = await orm.select().from(meta).where(eq(meta.key, "device_id"));
    if (stored[0]) return stored[0].value;
    const deviceId = options.deviceId ?? newDeviceId("pc");
    await orm.insert(meta).values({ key: "device_id", value: deviceId });
    const now = options.now();
    for (const { id, body } of defaultDocuments()) {
      const entry = { id: id as DocumentId, rev: PC_UNTOUCHED_REVISION, body: canonicalJson(body) };
      await writeEntry(orm, entry, now);
    }
    return deviceId;
  });
}

export async function openStore(options: OpenStoreOptions): Promise<Store> {
  const { dataDir, cipher } = options;
  const now = () => options.now();
  mkdirSync(dataDir, { recursive: true, mode: 0o700 });
  const database = openDatabase(join(dataDir, DATABASE_FILE), { now });
  try {
    const deviceId = await initialise(database, options);
    const pictures = createPictureStore(database, join(dataDir, PICTURE_FOLDER), now);
    return {
      documents: createDocumentStore(database, {
        deviceId,
        now,
        onScanDeleted: (scanId) => pictures.remove(scanId),
      }),
      pictures,
      settings: createSettingsStore(database),
      secrets: cipher
        ? new DatabaseSecretStore(database, cipher)
        : new EnvironmentSecretStore(options.env ?? process.env),
      chat: createChatStore(database, now),
      devices: createDeviceStore(database, now),
      deviceId,
      movedAside: database.movedAside,
      close: () => database.close(),
    };
  } catch (error) {
    await database.close();
    throw error;
  }
}
