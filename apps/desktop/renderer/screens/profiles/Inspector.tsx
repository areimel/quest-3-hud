import type { Profile } from "@quest3hud/schema/documents/profile";
import { useLatest } from "../../hooks/useLatest";
import { FollowSettings } from "./FollowSettings";
import { GroupInspector } from "./GroupInspector";
import { selectedGroup, selectedWidget, type GroupView } from "./groups";
import { ThemePicker } from "./ThemePicker";
import type { Command, Selection, WidgetInfo } from "./types";
import { WidgetInspector } from "./WidgetInspector";

interface Props {
  profile: Profile;
  groups: readonly GroupView[];
  widgets: readonly WidgetInfo[];
  selection: Selection | null;
  onSelect(selection: Selection): void;
  apply(command: Command): unknown;
}

export function Inspector({ profile, groups, widgets, selection, onSelect, apply }: Props) {
  const widget = selectedWidget(groups, selection);
  const group = selectedGroup(groups, selection);
  const latest = useLatest(groups);
  // Two cards, so that in a narrow window the selection can sit right under the visor.
  return (
    <div className="contents @4xl:flex @4xl:flex-col @4xl:gap-4">
      <aside aria-label="Selection" className="order-2 rounded-xl border bg-card p-3">
        {widget && <WidgetInspector profileId={profile.id} view={widget} groups={latest} widgets={widgets} onSelect={onSelect} />}
        {!widget && group && (
          <GroupInspector key={group.id} profile={profile} group={group} groups={groups} widgets={widgets} apply={apply} />
        )}
        {!widget && !group && <p className="text-xs text-muted-foreground">Select a widget on the visor to change it.</p>}
      </aside>
      <aside aria-label="Profile settings" className="order-4 flex flex-col gap-4 rounded-xl border bg-card p-3">
        <h2 className="font-semibold">Profile</h2>
        <ThemePicker profile={profile} />
        <FollowSettings profile={profile} />
      </aside>
    </div>
  );
}
