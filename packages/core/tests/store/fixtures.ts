import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { defaultNoteLists } from "@quest3hud/schema/documents/notes";
import type { NoteList } from "@quest3hud/schema/documents/notes";
import { openStore } from "../../src/store/open.ts";
import type { OpenStoreOptions, Store } from "../../src/store/open.ts";
import type { SecretCipher } from "../../src/store/secrets.ts";

export const PC = "pc_0000000000000001";
export const HS = "hs_00000000000000aa";
export const START = 1_798_675_200_000;

/** Reversible and unlike the plain text, which is all the tests need. */
export const cipher: SecretCipher = {
  encrypt: (plain) => Buffer.from(plain, "utf8").map((byte) => byte ^ 0x5a),
  decrypt: (data) => Buffer.from(data.map((byte) => byte ^ 0x5a)).toString("utf8"),
};

export function list(id: string, text = "A line"): NoteList {
  return { id, name: id, lines: [{ text, isCheckbox: false, done: false }] };
}

export const defaultList = () => defaultNoteLists()[0]!;

export const jpeg = (length = 16) => {
  const data = new Uint8Array(length);
  data.set([0xff, 0xd8, 0xff]);
  return data;
};

export const scan = (id: string) => ({
  id,
  savedUtcMs: START,
  label: "scissors",
  confidence: 0.9,
  distanceMetres: 0,
  description: { name: "Scissors", category: "Tool", summary: "Scissors.", details: [] },
  notes: "",
  tags: [],
});

export function temporaryStores() {
  const folders: string[] = [];
  const stores: Store[] = [];
  const clock = { time: START };
  return {
    clock,
    folder() {
      const dir = mkdtempSync(join(tmpdir(), "q3hud-store-"));
      folders.push(dir);
      return dir;
    },
    async open(options: Partial<OpenStoreOptions> = {}) {
      const store = await openStore({
        dataDir: options.dataDir ?? this.folder(),
        deviceId: PC,
        cipher,
        now: () => clock.time,
        ...options,
      });
      stores.push(store);
      return store;
    },
    async cleanUp() {
      // Closing twice throws; some tests close themselves.
      for (const store of stores.splice(0)) await store.close().catch(() => {});
      for (const dir of folders.splice(0)) rmSync(dir, { recursive: true, force: true });
      clock.time = START;
    },
  };
}
