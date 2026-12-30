import { useState } from "react";
import type { Profile } from "@quest3hud/schema/documents/profile";
import { PLACEABLE_SECTION_IDS } from "@quest3hud/schema/documents/profile";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { ConfirmDialog } from "../../components/ConfirmDialog";
import { groupRefusal } from "./fit";
import type { GroupView } from "./groups";
import { groupName, sectionName } from "./names";
import type { Command, SectionId, WidgetInfo } from "./types";

interface Props {
  profile: Profile;
  group: GroupView;
  groups: readonly GroupView[];
  widgets: readonly WidgetInfo[];
  apply(command: Command): unknown;
}

export function GroupInspector({ profile, group, groups, widgets, apply }: Props) {
  const [confirming, setConfirming] = useState(false);
  const at = { profileId: profile.id, groupId: group.id };
  const peers = groups.filter((g) => g.section === group.section);
  const place = peers.findIndex((g) => g.id === group.id);
  const others = groups.filter((g) => g.id !== group.id);
  const reorder = (delta: number) => apply({ name: "profiles.reorderGroup", input: { ...at, delta } });

  return (
    <div className="flex flex-col gap-3">
      <h2 className="font-semibold">Group</h2>
      <p className="text-xs text-muted-foreground">{groupName(widgets, group)}</p>
      <div className="flex flex-col gap-1">
        <Label htmlFor="group-section">Section</Label>
        <Select value={group.section} onValueChange={(section) => apply({ name: "profiles.moveGroup", input: { ...at, section: section as SectionId } })}>
          <SelectTrigger id="group-section" data-focus="group-section" className="w-full"><SelectValue /></SelectTrigger>
          <SelectContent>
            {PLACEABLE_SECTION_IDS.map((section) => {
              const reason = section === group.section ? null : groupRefusal(profile, section, group.id);
              return (
                <SelectItem key={section} value={section} disabled={reason !== null}>
                  {sectionName(section)}{reason && ` (${reason})`}
                </SelectItem>
              );
            })}
          </SelectContent>
        </Select>
      </div>
      {others.length > 0 && (
        <div className="flex flex-col gap-1">
          <Label htmlFor="group-merge">Merge into</Label>
          <Select value="" onValueChange={(targetGroupId) => apply({ name: "profiles.mergeGroups", input: { profileId: profile.id, sourceGroupId: group.id, targetGroupId } })}>
            <SelectTrigger id="group-merge" data-focus="group-merge" className="w-full"><SelectValue placeholder="Choose a group" /></SelectTrigger>
            <SelectContent>
              {others.map((g) => <SelectItem key={g.id} value={g.id}>{groupName(widgets, g)}</SelectItem>)}
            </SelectContent>
          </Select>
        </div>
      )}
      <div className="flex flex-wrap gap-2">
        <Button variant="outline" size="sm" data-focus="group:earlier" disabled={place <= 0} onClick={() => reorder(-1)}>Move earlier</Button>
        <Button variant="outline" size="sm" data-focus="group:later" disabled={place >= peers.length - 1} onClick={() => reorder(1)}>Move later</Button>
        <Button variant="outline" size="sm" onClick={() => setConfirming(true)}>Remove group</Button>
      </div>
      <ConfirmDialog
        open={confirming}
        onOpenChange={setConfirming}
        title="Remove this group?"
        description={`Removes ${groupName(widgets, group)} from "${profile.name}".`}
        confirmLabel="Remove"
        destructive
        onConfirm={() => apply({ name: "profiles.removeGroup", input: at })}
      />
    </div>
  );
}
