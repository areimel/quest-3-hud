import { limits } from "@quest3hud/schema/contract";
import { Input } from "@/components/ui/input";
import { useDraft } from "../../data/useDraft";

interface Props {
  name: string;
  save(name: string): Promise<unknown>;
  onDone(): void;
}

/** A profile's name, edited in place. */
export function NameField({ name, save, onDone }: Props) {
  const draft = useDraft(name, save);
  return (
    <Input
      autoFocus
      aria-label="Profile name"
      maxLength={limits.profile.nameTypedMaxLength}
      value={draft.value}
      onChange={(e) => draft.set(e.target.value)}
      onFocus={(e) => { draft.bind.onFocus(); e.target.select(); }}
      onBlur={() => { draft.bind.onBlur(); onDone(); }}
      onKeyDown={(e) => (e.key === "Enter" || e.key === "Escape") && e.currentTarget.blur()}
      className="h-7"
    />
  );
}
