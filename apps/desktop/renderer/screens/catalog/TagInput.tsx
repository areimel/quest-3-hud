import { limits } from "@quest3hud/schema/contract";
import { X } from "lucide-react";
import { useEffect, useRef, useState, type FocusEvent, type KeyboardEvent } from "react";
import { Badge } from "@/components/ui/badge";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useMutation } from "../../data/ops";
import { commitsOnBlur, planTags, suggestTags } from "./tagRules";

export function TagInput({ id, tags, inUse }: { id: string; tags: string[]; inUse: string[] }) {
  const [text, show] = useState("");
  // Also held outside the render, for the commit made as the field goes away.
  const typed = useRef("");
  const setText = (value: string) => { typed.current = value; show(value); };
  const suggested = useRef<HTMLDivElement>(null);
  const [refusal, setRefusal] = useState<string | null>(null);
  const add = useMutation("catalog.addTag");
  const remove = useMutation("catalog.removeTag");

  async function commit(entry: string) {
    const plan = planTags(entry, tags);
    setText(plan.rest);
    setRefusal(plan.refusal);
    for (const tag of plan.add) await add.run({ id, tag });
  }

  // Closing the sheet with Escape removes the field without a blur.
  const leave = useRef(() => {});
  leave.current = () => { if (typed.current.trim()) void commit(typed.current); };
  useEffect(() => () => leave.current(), []);

  function onBlur(e: FocusEvent<HTMLInputElement>) {
    const toSuggestion = suggested.current?.contains(e.relatedTarget) ?? false;
    if (commitsOnBlur({ toSuggestion, stillActive: document.activeElement === e.currentTarget })) leave.current();
  }

  function onKeyDown(e: KeyboardEvent<HTMLInputElement>) {
    if (e.nativeEvent.isComposing) return;
    if (e.key === "Enter" || e.key === ",") {
      e.preventDefault();
      void commit(text);
    } else if (e.key === "Backspace" && !text && !e.repeat) {
      const last = tags.at(-1);
      if (last) void remove.run({ id, tag: last });
    }
  }

  const suggestions = suggestTags(text, inUse, tags);
  return (
    <div className="flex flex-col gap-1.5">
      <div className="flex items-baseline justify-between">
        <Label htmlFor="scan-tags">Tags</Label>
        <span className="font-mono text-xs text-muted-foreground">{tags.length}/{limits.scanMaxTags}</span>
      </div>
      {tags.length > 0 && (
        <ul className="flex flex-wrap gap-1">
          {tags.map((tag) => (
            <li key={tag}>
              <Badge variant="secondary">
                {tag}
                <button type="button" aria-label={`Remove tag ${tag}`} onClick={() => void remove.run({ id, tag })} className="rounded-full outline-none focus-visible:ring-2 focus-visible:ring-ring">
                  <X aria-hidden="true" className="size-3" />
                </button>
              </Badge>
            </li>
          ))}
        </ul>
      )}
      <Input
        id="scan-tags"
        placeholder="Type a tag, then Enter or comma"
        value={text}
        aria-invalid={refusal !== null}
        onChange={(e) => {
          setRefusal(null);
          // A pasted list is taken at once.
          if (e.target.value.includes(",")) void commit(e.target.value);
          else setText(e.target.value);
        }}
        onKeyDown={onKeyDown}
        onBlur={onBlur}
      />
      {refusal && <p role="alert" className="text-sm text-destructive">{refusal}</p>}
      {suggestions.length > 0 && tags.length < limits.scanMaxTags && (
        <div
          ref={suggested}
          // A pressed suggestion must not first commit what was typed to find it.
          onMouseDown={(e) => e.preventDefault()}
          className="flex flex-wrap items-center gap-1"
        >
          <span className="text-xs text-muted-foreground">In use:</span>
          {suggestions.map((tag) => (
            <Badge key={tag} variant="outline" asChild>
              <button type="button" aria-label={`Add tag ${tag}`} onClick={() => void commit(tag)}>{tag}</button>
            </Badge>
          ))}
        </div>
      )}
    </div>
  );
}
