import { describe, expect, it } from "vitest";
import { deleteAll, deleteRecord, insertRecord, readAll, setPosition, updateRecord } from "../../electron/store/sql/tableEngine";
import { TABLES } from "../support/collections";
import { memoryDb } from "./sqlHelpers";

const base = { id: "0123456789abcdef", createdAt: 1, updatedAt: 2 };

describe("tableEngine", () => {
  it("round-trips a record, with booleans and nulls", () => {
    const db = memoryDb();
    const rec = { ...base, title: "Pay rent", done: true, due: "2026-12-31" };
    insertRecord(db, TABLES.tasks, rec, 0);
    insertRecord(db, TABLES.tasks, { ...base, id: "aaaaaaaaaaaaaaaa", title: "b", done: false, due: null }, 1);
    expect(readAll(db, TABLES.tasks)).toEqual([rec, { ...base, id: "aaaaaaaaaaaaaaaa", title: "b", done: false, due: null }]);
  });

  it("reads in position order, setPosition moves a row", () => {
    const db = memoryDb();
    const rec = (id: string, n: string) => ({ ...base, id, label: n, text: n });
    insertRecord(db, TABLES.snippets, rec("aaaaaaaaaaaaaaaa", "a"), 0);
    insertRecord(db, TABLES.snippets, rec("bbbbbbbbbbbbbbbb", "b"), 1);
    setPosition(db, TABLES.snippets, "aaaaaaaaaaaaaaaa", 2);
    expect(readAll(db, TABLES.snippets).map((r) => r.label)).toEqual(["b", "a"]);
  });

  it("update, delete and deleteAll", () => {
    const db = memoryDb();
    const def = TABLES.notes;
    const n = { ...base, title: "t", body: "b", pinned: false };
    insertRecord(db, def, n, 0);
    insertRecord(db, def, { ...n, id: "aaaaaaaaaaaaaaaa" }, 1);
    updateRecord(db, def, { ...n, body: "changed", pinned: true, updatedAt: 9 }, 0);
    expect(readAll(db, def)[0]).toMatchObject({ body: "changed", pinned: true, updatedAt: 9, createdAt: 1 });
    deleteRecord(db, def, n.id);
    expect(readAll(db, def).map((r) => r.id)).toEqual(["aaaaaaaaaaaaaaaa"]);
    deleteAll(db, def);
    expect(readAll(db, def)).toEqual([]);
  });

  it("the schema's CHECK constraints refuse what heal() would never produce", () => {
    const db = memoryDb();
    const bad = (rec: Record<string, unknown>, name: "tasks" | "snippets" | "notes") => () => insertRecord(db, TABLES[name], { ...base, ...rec }, 0);
    expect(bad({ title: "", done: false, due: null }, "tasks")).toThrow();
    expect(bad({ title: "x", done: false, due: "31/12/2026" }, "tasks")).toThrow();
    expect(bad({ label: "", text: "" }, "snippets")).toThrow();
    expect(bad({ id: "short", title: "", body: "", pinned: false }, "notes")).toThrow();
    expect(bad({ title: "ok", done: false, due: null }, "tasks")).not.toThrow();
  });
});
