import { useState } from "react";
import { limits } from "@quest3hud/schema/contract";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { useMutation } from "../../data/ops";
import { nameProblem } from "./counts";

const { maxNameLength } = limits.notes;

interface Props {
  lists: readonly { id: string; name: string }[];
  onCreated(id: string): void;
  onCancel(): void;
}

export function NewListField({ lists, onCreated, onCancel }: Props) {
  const create = useMutation("notes.createList");
  const [name, setName] = useState("");
  const problem = nameProblem(name, "", lists, maxNameLength);

  async function submit() {
    if (problem || create.pending) return;
    const list = await create.run({ name });
    if (list) onCreated(list.id);
  }

  return (
    <form
      className="flex flex-col gap-2 p-1"
      onSubmit={(event) => { event.preventDefault(); void submit(); }}
      onKeyDown={(event) => { if (event.key === "Escape") onCancel(); }}
    >
      <Input autoFocus aria-label="Name of the new list" placeholder="List name" maxLength={maxNameLength} value={name} onChange={(event) => setName(event.target.value)} />
      {name && problem && <p role="alert" className="px-1 text-xs text-destructive">{problem}</p>}
      <div className="flex gap-2">
        <Button type="submit" size="sm" disabled={problem !== null || create.pending}>Create</Button>
        <Button type="button" size="sm" variant="ghost" onClick={onCancel}>Cancel</Button>
      </div>
    </form>
  );
}
