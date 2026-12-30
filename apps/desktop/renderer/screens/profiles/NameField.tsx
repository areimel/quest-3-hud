import { useEffect, useRef, useState } from "react";
import { limits } from "@quest3hud/schema/contract";
import { Input } from "@/components/ui/input";
import { useLatest } from "../../hooks/useLatest";
import { nameToSave } from "./renameModel";

interface Props {
  name: string;
  save(name: string): Promise<unknown>;
  onDone(): void;
}

/** A profile's name, edited in place. Saved on Enter or on leaving the field; Escape cancels. */
export function NameField({ name, save, onDone }: Props) {
  const [original] = useState(name);
  const [value, setValue] = useState(name);
  const typed = useRef<string | null>(null);
  const latest = useLatest(save);
  const commit = () => {
    const next = nameToSave(original, typed.current);
    typed.current = null;
    if (next !== null) void latest.current(next);
  };
  useEffect(() => commit, []);   // leaving the screen saves what was typed
  return (
    <Input
      autoFocus
      aria-label="Profile name"
      maxLength={limits.profile.nameTypedMaxLength}
      value={value}
      onChange={(e) => { typed.current = e.target.value; setValue(e.target.value); }}
      onFocus={(e) => e.target.select()}
      onBlur={() => { commit(); onDone(); }}
      onKeyDown={(e) => {
        if (e.key === "Escape") typed.current = null;
        if (e.key === "Enter" || e.key === "Escape") e.currentTarget.blur();
      }}
      className="h-7"
    />
  );
}
