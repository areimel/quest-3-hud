// Widgets the profile holds that the headset will not show.
import { TriangleAlert } from "lucide-react";
import type { Profile } from "@quest3hud/schema/documents/profile";
import { Button } from "@/components/ui/button";
import type { GroupView } from "./groups";
import { sectionName, widgetName } from "./names";
import type { Command, Selection, WidgetInfo } from "./types";
import { WidgetMenu } from "./WidgetMenu";

interface Props {
  profile: Profile;
  groups: readonly GroupView[];
  widgets: readonly WidgetInfo[];
  onSelect(selection: Selection): void;
  apply(command: Command): unknown;
}

export function HiddenWidgets({ profile, groups, widgets, onSelect, apply }: Props) {
  const hidden = groups.flatMap((g) => g.widgets).filter((w) => w.shown !== "placed");
  if (hidden.length === 0) return null;
  return (
    <div role="status" className="rounded-md border border-live/60 bg-live/10 p-3">
      <p className="flex items-center gap-2 font-medium text-live">
        <TriangleAlert aria-hidden="true" className="size-4" />
        The headset will not show these
      </p>
      <ul className="mt-1">
        {hidden.map((view) => (
          <li key={`${view.groupId}:${view.index}`} className="flex items-center gap-2">
            <Button
              variant="link"
              size="sm"
              className="px-0 text-foreground"
              onClick={() => onSelect({ kind: "widget", groupId: view.groupId, index: view.index, widget: view.widget })}
            >
              {widgetName(widgets, view.widget)}
            </Button>
            <span className="text-muted-foreground">
              {sectionName(view.section)}, {view.shown === "overflow" ? "no room" : "not supported there"}
            </span>
            <WidgetMenu profile={profile} view={view} groups={groups} widgets={widgets} apply={apply} className="ml-auto" />
          </li>
        ))}
      </ul>
    </div>
  );
}
