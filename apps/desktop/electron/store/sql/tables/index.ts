import type { TableDef } from "../tableDef";

/**
 * One TableDef per collection, keyed by the collection name. A new collection also needs its CREATE TABLE in a
 * new migration and an entry in `IMPORT_ORDER`.
 */
export const TABLE_DEFS: Record<string, TableDef> = {};

/** Order for the JSON import: a collection whose records point at another (a foreign key) comes after it. */
export const IMPORT_ORDER: readonly string[] = [];
