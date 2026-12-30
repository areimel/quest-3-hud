import { existsSync, readFileSync, readdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { DatabaseSync } from "node:sqlite";
import { getTableConfig } from "drizzle-orm/sqlite-core";
import { afterEach, describe, expect, it } from "vitest";
import { openDatabase } from "../../src/store/db.ts";
import { MIGRATIONS } from "../../src/store/migrations.ts";
import { DATABASE_FILE } from "../../src/store/open.ts";
import * as schema from "../../src/store/schema.ts";
import { PC, START, list, temporaryStores } from "./fixtures.ts";

const temporary = temporaryStores();
afterEach(() => temporary.cleanUp());

const fileIn = (dir: string) => join(dir, DATABASE_FILE);

describe("database", () => {
  it("migrates an empty file to the tables of the Drizzle schema", async () => {
    const dir = temporary.folder();
    await (await temporary.open({ dataDir: dir })).close();
    const sqlite = new DatabaseSync(fileIn(dir));
    expect(sqlite.prepare("PRAGMA user_version").get()).toEqual({
      user_version: MIGRATIONS.at(-1)?.version,
    });
    for (const table of Object.values(schema)) {
      const { name, columns } = getTableConfig(table);
      const actual = sqlite.prepare(`PRAGMA table_info(${name})`).all() as { name: string }[];
      expect(actual.map((c) => c.name).sort()).toEqual(columns.map((c) => c.name).sort());
    }
    sqlite.close();
  });

  it("keeps content and the device id over a reopen, without seeding again", async () => {
    const dir = temporary.folder();
    const first = await temporary.open({ dataDir: dir });
    await first.documents.commit([
      { id: "notes/a", body: list("a") },
      { id: "notes/bench", deleted: true },
    ]);
    await first.close();
    const second = await temporary.open({ dataDir: dir, deviceId: "pc_ffffffffffffffff" });
    expect(second.deviceId).toBe(PC);
    expect(await second.documents.get("notes/a")).not.toBeNull();
    expect(await second.documents.get("notes/bench")).toBeNull();
    expect(second.movedAside).toBeNull();
  });

  it("brings a version 1 file up to date and keeps the pairing", async () => {
    const dir = temporary.folder();
    const before = openDatabase(fileIn(dir), { now: () => START, migrations: MIGRATIONS.slice(0, 1) });
    await before.close();
    const sqlite = new DatabaseSync(fileIn(dir));
    sqlite
      .prepare("INSERT INTO devices VALUES (?, ?, ?, ?, ?)")
      .run("hs_00000000000000aa", "Quest 3", new Uint8Array(32), START, START + 1);
    sqlite.close();

    const { devices } = await temporary.open({ dataDir: dir });
    expect(await devices.get()).toEqual({
      deviceId: "hs_00000000000000aa",
      name: "Quest 3",
      pairedMs: START,
      lastSeenMs: START + 1,
      lastSyncMs: null,
    });
  });

  it("refuses a database from a newer version and leaves it alone", async () => {
    const dir = temporary.folder();
    const sqlite = new DatabaseSync(fileIn(dir));
    sqlite.exec("PRAGMA user_version = 99");
    sqlite.close();
    const before = readFileSync(fileIn(dir));
    await expect(temporary.open({ dataDir: dir })).rejects.toMatchObject({ code: "unavailable" });
    expect(readFileSync(fileIn(dir))).toEqual(before);
    expect(readdirSync(dir)).toEqual([DATABASE_FILE]);
  });

  it("moves a damaged file aside and starts fresh", async () => {
    const dir = temporary.folder();
    writeFileSync(fileIn(dir), "this is not a database, not at all ".repeat(200));
    const store = await temporary.open({ dataDir: dir });
    expect(store.movedAside).toBe(`${fileIn(dir)}.bad-${START}`);
    expect(existsSync(store.movedAside!)).toBe(true);
    expect(await store.documents.list("notes")).toHaveLength(2);
  });

  it("rolls a failed transaction back and holds others out until it ends", async () => {
    const database = openDatabase(":memory:", { now: () => START });
    const { orm } = database;
    const failing = database.transaction(async () => {
      await orm.insert(schema.meta).values({ key: "a", value: "1" });
      await new Promise((done) => setTimeout(done, 5));
      throw new Error("stop");
    });
    const other = database.run(async () => {
      await orm.insert(schema.meta).values({ key: "b", value: "2" });
    });
    await expect(failing).rejects.toThrow("stop");
    await other;
    expect(await database.run(async () => orm.select().from(schema.meta))).toEqual([
      { key: "b", value: "2" },
    ]);
    await database.close();
  });
});
