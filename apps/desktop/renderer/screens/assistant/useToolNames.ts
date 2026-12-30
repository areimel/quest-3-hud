// The words for tool calls: operation summaries, and the names behind the ids in their input.
import { useEffect, useMemo, useState } from "react";
import { useOp } from "../../data/ops";
import type { Lookups } from "./toolText";

export interface ToolNames {
  summaries: ReadonlyMap<string, string>;
  lookups: Lookups;
}

export function useToolNames(): ToolNames {
  const [summaries, setSummaries] = useState<ReadonlyMap<string, string>>(new Map());
  useEffect(() => {
    window.app.invoke("ops:describe").then(
      (ops) => setSummaries(new Map(ops.map((op) => [op.name, op.summary]))),
      (e: unknown) => console.warn("ops:describe failed:", e),
    );
  }, []);
  const lists = useOp("notes.lists").data?.lists;
  const profiles = useOp("profiles.list").data?.profiles;
  const scans = useOp("catalog.list", {}).data?.scans;
  // One object until something in it changes, so saved messages are not drawn again.
  return useMemo(() => ({ summaries, lookups: { lists, profiles, scans } }), [summaries, lists, profiles, scans]);
}
