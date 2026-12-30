// What the grid shows: search, facets, filtering, sorting and the few readouts of a scan. Pure.
import type { LinkStatus } from "../../data/linkModel";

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

export type SearchState =
  /** `matched` answers what is typed; null when nothing is. */
  | { status: "current"; matched: ReadonlySet<string> | null }
  /** The answer is not in: `matched` is still that of the previous rows. */
  | { status: "pending"; matched: ReadonlySet<string> | null }
  | { status: "failed"; matched: ReadonlySet<string>; message: string };

export interface SearchInput {
  /** The text in the box, and the one the service was asked about. */
  typed: string;
  asked: string;
  /** The answer to `asked`; undefined until it is in. */
  ids: readonly string[] | undefined;
  error: string | null;
  /** `matched` of the last current state. */
  previous: ReadonlySet<string> | null;
}

export function searchState({ typed, asked, ids, error, previous }: SearchInput): SearchState {
  if (!typed) return { status: "current", matched: null };
  if (typed !== asked) return { status: "pending", matched: previous };
  if (error !== null) return { status: "failed", matched: new Set(), message: error };
  return ids ? { status: "current", matched: new Set(ids) } : { status: "pending", matched: previous };
}

export function emptyCatalogText(link: LinkStatus["state"]): string {
  const empty = "Nothing scanned yet.";
  if (link === "unpaired") return `${empty} Pair the headset, then use Scan mode: what you save appears here.`;
  if (link === "offline") return `${empty} Use Scan mode in the headset: what you save appears here when it reconnects.`;
  return `${empty} Use Scan mode in the headset: what you save appears here.`;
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
