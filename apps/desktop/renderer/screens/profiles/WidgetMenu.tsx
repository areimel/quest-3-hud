// Everything a drag can do to a widget, without a mouse.
import { MoreVertical } from "lucide-react";
import { useState } from "react";
import { toast } from "sonner";
import type { Profile } from "@quest3hud/schema/documents/profile";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuSeparator, DropdownMenuSub,
  DropdownMenuSubContent, DropdownMenuSubTrigger, DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { ConfirmDialog } from "../../components/ConfirmDialog";
import { widgetRefusal } from "./fit";
import { stillThere, type GroupView, type WidgetView } from "./groups";
import { SectionSubmenu } from "./menuParts";
import { groupName, widgetName } from "./names";
import type { Command, WidgetInfo } from "./types";

interface Props {
  profile: Profile;
  view: WidgetView;
  groups: readonly GroupView[];
  widgets: readonly WidgetInfo[];
  apply(command: Command): unknown;
  className?: string;
}

export function WidgetMenu({ profile, view, groups, widgets, apply, className }: Props) {
  const { groupId, index } = view;
  // What the dialog is about, kept while it closes.
  const [subject, setSubject] = useState(view);
  const [confirming, setConfirming] = useState(false);
  const at = { profileId: profile.id, groupId, index };
  const size = groups.find((g) => g.id === groupId)?.widgets.length ?? 1;
  const others = groups.filter((g) => g.id !== groupId);
  const reorder = (delta: number) => apply({ name: "profiles.reorderWidget", input: { ...at, delta } });
  const move = (to: { toSection: WidgetView["section"] } | { toGroupId: string }) =>
    apply({ name: "profiles.moveWidget", input: { ...at, ...to } });
  const remove = () => {
    // A sync may have put another widget at this place while the dialog was open.
    if (!stillThere(groups, subject)) return toast.error("The layout changed, so nothing was removed.", { id: "layout-changed" });
    apply({ name: "profiles.removeWidget", input: { profileId: profile.id, groupId: subject.groupId, index: subject.index } });
  };

  return (
    <>
      <DropdownMenu>
        <DropdownMenuTrigger asChild>
          <Button variant="ghost" size="icon-xs" className={className} data-focus={`menu:${groupId}:${index}`} aria-label={`Actions for ${widgetName(widgets, view.widget)}`}>
            <MoreVertical />
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent>
          <SectionSubmenu
            label="Move to…"
            current={view.section}
            refusal={(section) => widgetRefusal(profile, section, view.widget)}
            onPick={(toSection) => move({ toSection })}
          />
          {others.length > 0 && (
            <DropdownMenuSub>
              <DropdownMenuSubTrigger>Join group…</DropdownMenuSubTrigger>
              <DropdownMenuSubContent>
                {others.map((g) => (
                  <DropdownMenuItem key={g.id} onSelect={() => move({ toGroupId: g.id })}>{groupName(widgets, g)}</DropdownMenuItem>
                ))}
              </DropdownMenuSubContent>
            </DropdownMenuSub>
          )}
          {size > 1 && <DropdownMenuItem onSelect={() => move({ toSection: view.section })}>Move into its own group</DropdownMenuItem>}
          <DropdownMenuItem disabled={index === 0} onSelect={() => reorder(-1)}>Move up</DropdownMenuItem>
          <DropdownMenuItem disabled={index >= size - 1} onSelect={() => reorder(1)}>Move down</DropdownMenuItem>
          <DropdownMenuSeparator />
          <DropdownMenuItem variant="destructive" onSelect={() => { setSubject(view); setConfirming(true); }}>Remove</DropdownMenuItem>
        </DropdownMenuContent>
      </DropdownMenu>
      <ConfirmDialog
        open={confirming}
        onOpenChange={setConfirming}
        title="Remove this widget?"
        description={`Removes ${widgetName(widgets, subject.widget)} from "${profile.name}".`}
        confirmLabel="Remove"
        destructive
        onConfirm={remove}
      />
    </>
  );
}
