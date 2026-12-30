// What the grid shows: facets, filtering, sorting and the few readouts of a scan. Pure.

export interface ScanRow {
  id: string;
  title: string;
  category: string;
  savedUtcMs: number;
  tags: string[];
  hasPicture: boolean;
}

export type SortOrder = "newest" | "oldest" | "name";

export interface Filters {
  /** Ids the search matched; null when there is no search. */
  matched: ReadonlySet<string> | null;
  tag: string | null;
  category: string | null;
  sort: SortOrder;
}

const collator = new Intl.Collator(undefined, { sensitivity: "base", numeric: true });
const newestFirst = (a: ScanRow, b: ScanRow): number => b.savedUtcMs - a.savedUtcMs || collator.compare(a.id, b.id);

const ORDERS: Record<SortOrder, (a: ScanRow, b: ScanRow) => number> = {
  newest: newestFirst,
  oldest: (a, b) => newestFirst(b, a),
  name: (a, b) => collator.compare(a.title, b.title) || newestFirst(a, b),
};

export function visibleScans<T extends ScanRow>(rows: readonly T[], { matched, tag, category, sort }: Filters): T[] {
  return rows
    .filter((row) => (!matched || matched.has(row.id))
      && (tag === null || row.tags.includes(tag))
      && (category === null || row.category === category))
    .sort(ORDERS[sort]);
}

const sortedUnique = (values: Iterable<string>): string[] => [...new Set(values)].filter(Boolean).sort(collator.compare);

/** The tags and categories in use, for the filters and the tag suggestions. */
export function facets(rows: readonly ScanRow[]): { tags: string[]; categories: string[] } {
  return { tags: sortedUnique(rows.flatMap((r) => r.tags)), categories: sortedUnique(rows.map((r) => r.category)) };
}

export const countText = (shown: number, total: number): string =>
  shown === total ? `${total} ${total === 1 ? "scan" : "scans"}` : `${shown} of ${total}`;

export const exportedText = ({ scanCount, pictureCount }: { scanCount: number; pictureCount: number }): string =>
  `Exported ${scanCount} ${scanCount === 1 ? "scan" : "scans"} and ${pictureCount} ${pictureCount === 1 ? "picture" : "pictures"}`;

const dateFormat = new Intl.DateTimeFormat(undefined, { dateStyle: "medium" });
const dateTimeFormat = new Intl.DateTimeFormat(undefined, { dateStyle: "medium", timeStyle: "short" });
export const savedDate = (utcMs: number): string => dateFormat.format(utcMs);
export const savedDateTime = (utcMs: number): string => dateTimeFormat.format(utcMs);

export const confidenceText = (confidence: number): string => `${Math.round(confidence * 100)}%`;
/** 0 means the headset did not know. */
export const distanceText = (metres: number): string => (metres > 0 ? `${metres.toFixed(metres < 10 ? 2 : 0)} m` : "Unknown");
