import { CHAT_MODEL_NAME_MAX_LENGTH } from "@quest3hud/schema/chat";
import { useEffect, useState } from "react";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import type { OpInput } from "@quest3hud/core/ops/registry";
import { useMutation } from "../../data/ops";
import { useDraft } from "../../data/useDraft";
import { defaultModel, missing, pendingAfterSave, pickProvider, shownChoice, type Choice, type Provider, type Task } from "./aiModel";

const TITLES: Record<Task, string> = { vision: "Scan descriptions", chat: "Assistant" };

function ModelField({ id, value, placeholder, save }: { id: string; value: string; placeholder: string; save(model: string): Promise<unknown> }) {
  const draft = useDraft(value, (model) => (model.trim() ? save(model.trim()) : false), { delayMs: 800 });
  return (
    <Input id={id} className="font-mono" spellCheck={false} maxLength={CHAT_MODEL_NAME_MAX_LENGTH} placeholder={placeholder || "Model id"}
      value={draft.value} onChange={(e) => draft.set(e.target.value)} {...draft.bind}
      onKeyDown={(e) => { if (e.key === "Enter") draft.flush(); }} />
  );
}

/** The provider and model one task uses. */
export function ModelRow({ task, providers, saved }: { task: Task; providers: readonly Provider[]; saved: Choice | null }) {
  const set = useMutation("ai.setModels");
  const [pending, setPending] = useState<Choice | null>(null);
  const shown = shownChoice(saved, pending);
  const provider = providers.find((p) => p.id === shown?.provider);
  const why = provider && missing(provider);
  // A choice saved from anywhere (here, the CLI) replaces the pick.
  useEffect(() => setPending(null), [saved?.provider, saved?.model]);
  async function save(choice: Choice) {
    const done = await set.run({ [task]: choice } as OpInput<"ai.setModels">);
    setPending((current) => pendingAfterSave(current, choice, !!done));
    return done;
  }
  return (
    <fieldset className="grid gap-1">
      <legend className="mb-1 font-medium">{TITLES[task]}</legend>
      <div className="grid grid-cols-[minmax(9rem,1fr)_2fr] gap-2">
        <div className="grid gap-1">
          <Label htmlFor={`${task}-provider`} className="text-xs text-muted-foreground">Provider</Label>
          <Select value={shown?.provider ?? ""} onValueChange={(id) => {
            const next = pickProvider(id, task, providers, saved);
            setPending(next.draft);
            if (next.save) void save(next.draft);
          }}>
            <SelectTrigger id={`${task}-provider`} className="w-full"><SelectValue placeholder="None" /></SelectTrigger>
            <SelectContent>{providers.map((p) => <SelectItem key={p.id} value={p.id}>{p.label}</SelectItem>)}</SelectContent>
          </Select>
        </div>
        <div className="grid gap-1">
          <Label htmlFor={`${task}-model`} className="text-xs text-muted-foreground">Model</Label>
          {shown
            ? <ModelField key={shown.provider} id={`${task}-model`} value={shown.model} placeholder={defaultModel(provider, task)}
                save={(model) => save({ provider: shown.provider, model })} />
            : <Input id={`${task}-model`} disabled />}
        </div>
      </div>
      {why && <p className="text-xs text-destructive">{provider.label}: {why}</p>}
      {shown && !shown.model && <p className="text-xs text-muted-foreground">Type a model id to use this provider.</p>}
    </fieldset>
  );
}
