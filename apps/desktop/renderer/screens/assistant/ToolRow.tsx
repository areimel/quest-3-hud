import { Ban, Check, Loader2, RefreshCw, X } from "lucide-react";
import type { ToolState } from "./chatModel";
import { rowText, targetText } from "./toolText";
import type { ToolNames } from "./useToolNames";

const STATES = {
  running: { icon: Loader2, label: "Working", tone: "animate-spin motion-reduce:animate-none" },
  ok: { icon: Check, label: "Done", tone: "text-signal" },
  failed: { icon: X, label: "Failed", tone: "text-destructive" },
  refused: { icon: Ban, label: "Refused", tone: "" },
  timedOut: { icon: Ban, label: "Not answered in time", tone: "" },
  changed: { icon: RefreshCw, label: "Not done: it changed while you were deciding", tone: "text-live" },
  stopped: { icon: Ban, label: "Stopped", tone: "" },
} as const;

interface Props {
  name: string;
  input?: unknown;
  /** The service's words from the confirmation, when there was one. */
  confirmed?: string | undefined;
  state: ToolState;
  note?: string | undefined;
  names: ToolNames;
}

/** One quiet line for one thing the assistant did. */
export function ToolRow({ name, input, confirmed, state, note, names }: Props) {
  const { icon: Icon, label, tone } = STATES[state];
  const target = confirmed ?? targetText(name, input, names.lookups);
  const said = state === "ok" || state === "running" ? null : note ? `${label}: ${note}` : label;
  return (
    <p className="flex items-start gap-2 text-xs text-muted-foreground">
      <Icon aria-hidden="true" className={`mt-0.5 size-3.5 shrink-0 ${tone}`} />
      <span className="min-w-0 break-words">
        <span className="sr-only">{label}. </span>
        {rowText(name, names.summaries.get(name))}
        {target && <span className="text-foreground"> · {target}</span>}
        {said && <span> ({said})</span>}
      </span>
    </p>
  );
}
