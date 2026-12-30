import { useEffect, useRef, useState } from "react";
import { MoreHorizontal } from "lucide-react";
import { limits } from "@quest3hud/schema/contract";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from "@/components/ui/dropdown-menu";
import { Input } from "@/components/ui/input";
import { useMutation, useOp } from "../../data/ops";
import { useDraft } from "../../data/useDraft";
import { listCount, nameProblem } from "./counts";

const { maxNameLength } = limits.notes;

export interface ListSummary { id: string; name: string; lineCount: number; openCount: number }

interface Props {
  list: ListSummary;
  lists: readonly ListSummary[];
  selected: boolean;
  renaming: boolean;
  onSelect(): void;
  onRename(on: boolean): void;
  onDelete(): void;
}

export function ListRow({ list, lists, selected, renaming, onSelect, onRename, onDelete }: Props) {
  // The summary has no number of tick boxes, so the list itself is read.
  const { data } = useOp("notes.get", { listId: list.id });
  const name = useRef<HTMLButtonElement>(null);
  const chosen = useRef<"rename" | "delete" | null>(null);
  const refocus = useRef(false);
  const onlyOne = lists.length <= 1;

  useEffect(() => {
    if (renaming || !refocus.current) return;
    refocus.current = false;
    name.current?.focus();
  }, [renaming]);

  if (renaming) {
    return (
      <li className="p-1">
        <RenameField
          key={list.id}
          list={list}
          lists={lists}
          done={(byKey) => { refocus.current ||= byKey; onRename(false); }}
        />
      </li>
    );
  }
  return (
    <li className={`flex items-center gap-1 rounded-md pr-1 ${selected ? "bg-accent" : "hover:bg-accent/50"}`}>
      <button
        ref={name}
        type="button"
        aria-current={selected || undefined}
        onClick={onSelect}
        onDoubleClick={() => onRename(true)}
        onKeyDown={(event) => { if (event.key === "F2") onRename(true); }}
        className="min-w-0 flex-1 rounded-md px-3 py-2 text-left outline-none focus-visible:ring-2 focus-visible:ring-ring"
      >
        <span className="block truncate text-sm font-medium">{list.name}</span>
        <span className="block font-mono text-xs text-muted-foreground">{data ? listCount(data.lines) : "\u00a0"}</span>
      </button>
      <DropdownMenu>
        <DropdownMenuTrigger asChild>
          <Button variant="ghost" size="icon-sm" aria-label={`Options for ${list.name}`}>
            <MoreHorizontal aria-hidden="true" />
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent
          align="end"
          onCloseAutoFocus={(event) => {
            const action = chosen.current;
            chosen.current = null;
            if (!action) return;
            event.preventDefault();
            if (action === "rename") onRename(true);
            else onDelete();
          }}
        >
          <DropdownMenuItem onSelect={() => { chosen.current = "rename"; }}>Rename</DropdownMenuItem>
          <DropdownMenuItem variant="destructive" disabled={onlyOne} onSelect={() => { chosen.current = "delete"; }}>
            {onlyOne ? "The last list cannot be deleted" : "Delete list"}
          </DropdownMenuItem>
        </DropdownMenuContent>
      </DropdownMenu>
    </li>
  );
}

function RenameField({ list, lists, done }: { list: ListSummary; lists: readonly ListSummary[]; done(byKey: boolean): void }) {
  const rename = useMutation("notes.renameList");
  const [original] = useState(list.name);
  const draft = useDraft(list.name, (name) =>
    // A name that is blank or taken is held back and explained below the field, not sent.
    nameProblem(name, list.id, lists, maxNameLength) ? Promise.resolve(false) : rename.run({ listId: list.id, name }));
  const problem = nameProblem(draft.value, list.id, lists, maxNameLength);
  return (
    <>
      <Input
        autoFocus
        aria-label={`New name for ${original}`}
        aria-invalid={problem !== null}
        maxLength={maxNameLength}
        value={draft.value}
        onChange={(event) => draft.set(event.target.value)}
        onFocus={(event) => { draft.bind.onFocus(); event.target.select(); }}
        onBlur={() => { draft.bind.onBlur(); done(false); }}
        onKeyDown={(event) => {
          if (event.key === "Enter" && !problem) { draft.flush(); done(true); }
          if (event.key === "Escape") { draft.set(original); draft.flush(); done(true); }
        }}
      />
      {problem && <p role="alert" className="mt-1 px-1 text-xs text-destructive">{problem}</p>}
    </>
  );
}
