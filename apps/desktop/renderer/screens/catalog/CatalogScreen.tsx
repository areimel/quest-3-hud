import { ScanSearch, Trash2 } from "lucide-react";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "../../components/EmptyState";
import { Screen } from "../../components/Screen";
import { useMutation, useOp } from "../../data/ops";
import type { ScreenProps } from "../types";
import { countText, facets, visibleScans, type SortOrder } from "./catalogModel";
import { DeleteScans } from "./DeleteScans";
import { ExportScans } from "./ExportScans";
import { ScanCard } from "./ScanCard";
import { ScanSheet } from "./ScanSheet";
import { Toolbar } from "./Toolbar";
import { useMissingPictures } from "./useMissingPictures";

const GRID = "grid grid-cols-[repeat(auto-fill,minmax(12rem,1fr))] gap-3";

function useSettled(value: string, delayMs: number): string {
  const [settled, setSettled] = useState(value);
  useEffect(() => {
    const timer = setTimeout(() => setSettled(value), delayMs);
    return () => clearTimeout(timer);
  }, [value, delayMs]);
  return settled;
}

export default function CatalogScreen({ itemId, navigate }: ScreenProps) {
  const [search, setSearch] = useState("");
  const [tag, setTag] = useState<string | null>(null);
  const [category, setCategory] = useState<string | null>(null);
  const [sort, setSort] = useState<SortOrder>("newest");
  const [selection, setSelection] = useState<ReadonlySet<string> | null>(null);
  const remove = useMutation("catalog.delete");

  const all = useOp("catalog.list");
  const needle = useSettled(search.trim(), 150);
  // The service searches the text the rows do not carry (summary, details, notes).
  const found = useOp("catalog.list", needle ? { search: needle } : null, { keepPrevious: true });
  const rows = all.data?.scans ?? [];

  const { tags, categories } = useMemo(() => facets(rows), [all.data]);
  const matched = useMemo(() => (needle && found.data ? new Set(found.data.scans.map((s) => s.id)) : null), [needle, found.data]);
  const shown = useMemo(() => visibleScans(rows, { matched, tag, category, sort }), [all.data, matched, tag, category, sort]);
  useMissingPictures(rows.filter((r) => !r.hasPicture).map((r) => r.id).join(), all.refresh);

  const selecting = selection !== null;
  // Only what can be seen is deleted: a filtered-out card does not count as selected.
  const chosen = selection ? shown.filter((s) => selection.has(s.id)).map((s) => s.id) : [];

  const pick = useCallback((id: string) => {
    if (!selecting) return navigate("catalog", id);
    setSelection((old) => {
      const next = new Set(old);
      if (!next.delete(id)) next.add(id);
      return next;
    });
  }, [selecting, navigate]);

  async function deleteChosen() {
    for (const id of chosen) await remove.run({ id });
    setSelection(null);
  }

  const clearFilters = () => { setSearch(""); setTag(null); setCategory(null); };

  const actions = rows.length > 0 && (selecting ? (
    <>
      <Button variant="outline" onClick={() => setSelection(new Set(shown.map((s) => s.id)))}>Select all shown</Button>
      <ExportScans ids={chosen} label={`Export ${chosen.length}`} />
      <DeleteScans what={chosen.length === 1 ? "1 scan" : `${chosen.length} scans`} onConfirm={deleteChosen}>
        <Button variant="destructive" disabled={chosen.length === 0 || remove.pending}>
          <Trash2 aria-hidden="true" /> Delete {chosen.length}
        </Button>
      </DeleteScans>
      <Button variant="ghost" onClick={() => setSelection(null)}>Done</Button>
    </>
  ) : (
    <>
      <ExportScans ids={null} label="Export all" />
      <Button variant="outline" onClick={() => setSelection(new Set())}>Select</Button>
    </>
  ));

  return (
    <Screen title="Catalog" description="Objects saved by Scan mode." actions={actions || undefined}>
      {all.error && (
        <div role="alert" className="flex items-center gap-3 rounded-md border border-destructive/50 px-3 py-2">
          <p className="min-w-0 flex-1">{all.error.message}</p>
          <Button size="sm" variant="outline" onClick={all.refresh}>Retry</Button>
        </div>
      )}
      {all.loading && (
        <div className={GRID}>{Array.from({ length: 8 }, (_, i) => <Skeleton key={i} className="h-52" />)}</div>
      )}
      {all.data && rows.length === 0 && (
        <EmptyState icon={ScanSearch} message="Nothing scanned yet. Pair the headset, then use Scan mode: what you save appears here.">
          <Button variant="outline" onClick={() => navigate("headset")}>Go to Headset</Button>
        </EmptyState>
      )}
      {rows.length > 0 && (
        <>
          <Toolbar
            search={search} onSearch={setSearch}
            tag={tag} tags={tags} onTag={setTag}
            category={category} categories={categories} onCategory={setCategory}
            sort={sort} onSort={setSort}
            count={countText(shown.length, rows.length)}
          />
          {found.error && <p role="alert" className="text-destructive">{found.error.message}</p>}
          {shown.length === 0 ? (
            <EmptyState icon={ScanSearch} message="No scans match.">
              <Button variant="outline" onClick={clearFilters}>Clear search and filters</Button>
            </EmptyState>
          ) : (
            <ul className={GRID}>
              {shown.map((scan) => (
                <ScanCard key={scan.id} scan={scan} selecting={selecting} selected={selection?.has(scan.id) ?? false} onPick={pick} />
              ))}
            </ul>
          )}
        </>
      )}
      <ScanSheet id={itemId} tagsInUse={tags} navigate={navigate} />
    </Screen>
  );
}
