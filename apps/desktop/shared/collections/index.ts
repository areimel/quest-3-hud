import type { CollectionSpec, RecordBase } from "./base";

/**
 * The template's generic record collections. The companion declares none here (its data lives behind the core
 * package); the store backends stay generic over this map.
 */
export const COLLECTIONS: Record<string, CollectionSpec<unknown>> = {};
export type CollectionName = string;
export type FieldsOf<N extends CollectionName> = N extends string ? unknown : never;
export type RecordOf<N extends CollectionName> = RecordBase & FieldsOf<N>;
export type AnyRecord = RecordBase;
