import { MoreVertical } from "lucide-react";
import { useState } from "react";
import { themeNames, type ThemeId } from "@quest3hud/schema/contract";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuSeparator, DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { cn } from "@/lib/utils";
import { useMutation } from "../../data/ops";
import { ConfirmDialog } from "../../components/ConfirmDialog";
import { NameField } from "./NameField";
import type { ProfileSummary } from "./types";

interface Props {
  profile: ProfileSummary;
  selected: boolean;
  onSelect(profileId: string): void;
}

export function ProfileRow({ profile, selected, onSelect }: Props) {
  const { id: profileId, name, shipped, modified, active, widgetCount, themeId } = profile;
  const [renaming, setRenaming] = useState(false);
  // What the dialog asks is kept apart from whether it is open, so its text stays while it closes.
  const [asked, setAsked] = useState<"delete" | "reset">("delete");
  const [confirming, setConfirming] = useState(false);
  const ask = (what: "delete" | "reset") => { setAsked(what); setConfirming(true); };
  const activate = useMutation("profiles.activate");
  const rename = useMutation("profiles.rename");
  const duplicate = useMutation("profiles.duplicate");
  const remove = useMutation("profiles.delete");
  const reset = useMutation("profiles.reset");

  return (
    <li className={cn("flex items-start gap-1 rounded-md border bg-card p-2", selected && "border-ring bg-accent")}>
      <div className="min-w-0 flex-1">
        {renaming ? (
          <NameField name={name} save={(next) => rename.run({ profileId, name: next })} onDone={() => setRenaming(false)} />
        ) : (
          <button
            type="button"
            aria-current={selected}
            onClick={() => onSelect(profileId)}
            className="block w-full truncate rounded text-left font-medium outline-none focus-visible:ring-2 focus-visible:ring-ring"
          >
            {name}
          </button>
        )}
        <p className="truncate text-xs text-muted-foreground">
          {themeNames[themeId as ThemeId] ?? themeId}, {widgetCount} {widgetCount === 1 ? "widget" : "widgets"}
        </p>
        <div className="mt-1 flex flex-wrap gap-1">
          {active && <Badge>Active</Badge>}
          {shipped && <Badge variant="secondary">Built in</Badge>}
          {modified && <Badge variant="outline">Modified</Badge>}
        </div>
      </div>
      <DropdownMenu>
        <DropdownMenuTrigger asChild>
          <Button variant="ghost" size="icon-xs" aria-label={`Actions for ${name}`}><MoreVertical /></Button>
        </DropdownMenuTrigger>
        {/* Keeps focus from returning to the trigger, which would close the name field. */}
        <DropdownMenuContent onCloseAutoFocus={(e) => renaming && e.preventDefault()}>
          <DropdownMenuItem disabled={active} onSelect={() => activate.run({ profileId })}>Make active</DropdownMenuItem>
          <DropdownMenuItem onSelect={() => setRenaming(true)}>Rename</DropdownMenuItem>
          <DropdownMenuItem onSelect={async () => { const made = await duplicate.run({ profileId }); if (made) onSelect(made.profile.id); }}>
            Duplicate
          </DropdownMenuItem>
          <DropdownMenuSeparator />
          {shipped && <DropdownMenuItem disabled={!modified} onSelect={() => ask("reset")}>Reset to original</DropdownMenuItem>}
          <DropdownMenuItem variant="destructive" disabled={shipped} onSelect={() => ask("delete")} className="flex-col items-start gap-0">
            Delete
            {shipped && <span className="text-xs">Built in, so it cannot be deleted</span>}
          </DropdownMenuItem>
        </DropdownMenuContent>
      </DropdownMenu>
      <ConfirmDialog
        open={confirming}
        onOpenChange={setConfirming}
        title={asked === "reset" ? `Reset "${name}"?` : `Delete "${name}"?`}
        description={asked === "reset" ? "Your changes to this profile are discarded." : "It is removed from this PC and the headset."}
        confirmLabel={asked === "reset" ? "Reset" : "Delete"}
        destructive
        onConfirm={() => (asked === "reset" ? reset.run({ profileId }) : remove.run({ profileId }))}
      />
    </li>
  );
}
