// Everything a drag can do to a widget, without a mouse.
import { MoreVertical } from "lucide-react";
import type { Profile } from "@quest3hud/schema/documents/profile";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuSeparator, DropdownMenuSub,
  DropdownMenuSubContent, DropdownMenuSubTrigger, DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { widgetRefusal } from "./fit";
import type { GroupView, WidgetView } from "./groups";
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
  const at = { profileId: profile.id, groupId, index };
  const size = groups.find((g) => g.id === groupId)?.widgets.length ?? 1;
  const others = groups.filter((g) => g.id !== groupId);
  const reorder = (delta: number) => apply({ name: "profiles.reorderWidget", input: { ...at, delta } });
  const move = (to: { toSection: WidgetView["section"] } | { toGroupId: string }) =>
    apply({ name: "profiles.moveWidget", input: { ...at, ...to } });

  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="ghost" size="icon-xs" className={className} aria-label={`Actions for ${widgetName(widgets, view.widget)}`}>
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
        <DropdownMenuItem variant="destructive" onSelect={() => apply({ name: "profiles.removeWidget", input: at })}>Remove</DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
