import { Plus } from "lucide-react";
import { useState } from "react";
import { limits } from "@quest3hud/schema/contract";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { useMutation } from "../../data/ops";
import { ProfileRow } from "./ProfileRow";
import type { ProfileSummary } from "./types";

interface Props {
  profiles: readonly ProfileSummary[];
  selectedId: string | null;
  onSelect(profileId: string): void;
}

export function ProfileList({ profiles, selectedId, onSelect }: Props) {
  return (
    <nav aria-label="Profiles" className="flex flex-col gap-2">
      <ul className="grid grid-cols-[repeat(auto-fill,minmax(11rem,1fr))] gap-2">
        {profiles.map((profile) => (
          <ProfileRow key={profile.id} profile={profile} selected={profile.id === selectedId} onSelect={onSelect} />
        ))}
      </ul>
      <NewProfile onSelect={onSelect} />
    </nav>
  );
}

function NewProfile({ onSelect }: { onSelect(profileId: string): void }) {
  const [name, setName] = useState<string | null>(null);
  const create = useMutation("profiles.create");

  if (name === null) {
    return <Button variant="outline" size="sm" className="self-start" onClick={() => setName("")}><Plus /> New profile</Button>;
  }
  return (
    <form
      className="flex flex-wrap gap-2"
      onSubmit={async (e) => {
        e.preventDefault();
        const made = await create.run({ name });
        if (!made) return;
        setName(null);
        onSelect(made.profile.id);
      }}
      onKeyDown={(e) => e.key === "Escape" && setName(null)}
    >
      <Input
        autoFocus
        aria-label="New profile name"
        placeholder="Name"
        maxLength={limits.profile.nameTypedMaxLength}
        value={name}
        onChange={(e) => setName(e.target.value)}
      />
      <Button type="submit" size="sm" disabled={!name.trim() || create.pending}>Create</Button>
      <Button type="button" variant="ghost" size="sm" onClick={() => setName(null)}>Cancel</Button>
    </form>
  );
}
