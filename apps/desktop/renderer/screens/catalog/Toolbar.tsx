import { Input } from "@/components/ui/input";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import type { SortOrder } from "./catalogModel";

interface Props {
  search: string;
  onSearch(value: string): void;
  tag: string | null;
  tags: string[];
  onTag(value: string | null): void;
  category: string | null;
  categories: string[];
  onCategory(value: string | null): void;
  sort: SortOrder;
  onSort(value: SortOrder): void;
  count: string;
}

// Select values cannot be empty, and a tag may be any word: real values are prefixed.
const ALL = "all";

function Facet({ label, all, value, values, onChange }: { label: string; all: string; value: string | null; values: string[]; onChange(v: string | null): void }) {
  // A filter whose last scan has gone stays listed, so it can be seen and cleared.
  const options = value === null || values.includes(value) ? values : [value, ...values];
  return (
    <Select value={value === null ? ALL : `=${value}`} onValueChange={(v) => onChange(v === ALL ? null : v.slice(1))}>
      <SelectTrigger aria-label={label} className="max-w-48"><SelectValue /></SelectTrigger>
      <SelectContent>
        <SelectItem value={ALL}>{all}</SelectItem>
        {options.map((v) => <SelectItem key={v} value={`=${v}`}>{v}</SelectItem>)}
      </SelectContent>
    </Select>
  );
}

export function Toolbar(p: Props) {
  return (
    <div className="flex flex-wrap items-center gap-2">
      <Input type="search" aria-label="Search scans" placeholder="Search names, notes, tags" value={p.search} onChange={(e) => p.onSearch(e.target.value)} className="w-64" />
      <Facet label="Filter by tag" all="All tags" value={p.tag} values={p.tags} onChange={p.onTag} />
      <Facet label="Filter by category" all="All categories" value={p.category} values={p.categories} onChange={p.onCategory} />
      <Select value={p.sort} onValueChange={(v) => p.onSort(v as SortOrder)}>
        <SelectTrigger aria-label="Sort by"><SelectValue /></SelectTrigger>
        <SelectContent>
          <SelectItem value="newest">Newest first</SelectItem>
          <SelectItem value="oldest">Oldest first</SelectItem>
          <SelectItem value="name">Name</SelectItem>
        </SelectContent>
      </Select>
      <p role="status" className="ml-auto font-mono text-xs text-muted-foreground">{p.count}</p>
    </div>
  );
}
