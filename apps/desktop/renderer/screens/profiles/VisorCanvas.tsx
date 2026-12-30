// The visor drawn to scale from the layout the service computes.
import type { Profile } from "@quest3hud/schema/documents/profile";
import { toBox, unionBox } from "./geometry";
import { GroupHandle } from "./GroupHandle";
import type { GroupView } from "./groups";
import { groupName, widgetName } from "./names";
import { SectionZone } from "./SectionZone";
import type { Command, Layout, Selection, WidgetInfo } from "./types";
import type { DragState } from "./useDragDrop";
import { useWidth } from "./useWidth";
import { WidgetCard } from "./WidgetCard";
import { WidgetMenu } from "./WidgetMenu";

interface Props {
  profile: Profile;
  layout: Layout;
  groups: readonly GroupView[];
  widgets: readonly WidgetInfo[];
  drag: DragState;
  selection: Selection | null;
  onSelect(selection: Selection): void;
  apply(command: Command): unknown;
}

export function VisorCanvas({ profile, layout, groups, widgets, drag, selection, onSelect, apply }: Props) {
  const [ref, width] = useWidth();
  const { bounds } = layout;
  const scale = width / bounds.width;
  // Drawn above the cards, which would otherwise hide why a full section refuses.
  const refusing = layout.sections.find((s) => s.id === drag.over && !s.overlayOnly && drag.fits[s.id]?.fits === false);

  return (
    <div className="rounded-xl border bg-card p-3">
      <div ref={ref} className="relative mx-auto w-full max-w-[60rem]" style={{ aspectRatio: `${bounds.width} / ${bounds.height}` }}>
        {width > 0 && (
          <>
            {layout.sections.map((section) => (
              <SectionZone key={section.id} section={section} box={toBox(section.rect, bounds, scale)} drag={drag} />
            ))}
            {groups.map((group) => {
              const placed = group.widgets.filter((w) => w.rect);
              return placed.map((view) => (
                <WidgetCard
                  key={`${view.groupId}:${view.index}`}
                  view={view}
                  box={toBox(view.rect!, bounds, scale)}
                  name={widgetName(widgets, view.widget)}
                  optionInfo={widgets.find((w) => w.id === view.widget)?.options ?? []}
                  selected={selection?.kind === "widget" && selection.groupId === view.groupId && selection.index === view.index}
                  onSelect={() => onSelect({ kind: "widget", groupId: view.groupId, index: view.index, widget: view.widget })}
                  menu={<WidgetMenu profile={profile} view={view} groups={groups} widgets={widgets} apply={apply} />}
                />
              ));
            })}
            {groups.filter((g) => g.widgets.length > 1).map((group) => {
              const box = unionBox(group.widgets.flatMap((w) => (w.rect ? [toBox(w.rect, bounds, scale)] : [])));
              return box && (
                <GroupHandle
                  key={group.id}
                  group={group}
                  box={box}
                  label={groupName(widgets, group)}
                  selected={selection?.kind === "group" && selection.groupId === group.id}
                  onSelect={() => onSelect({ kind: "group", groupId: group.id })}
                />
              );
            })}
            {drag.source && refusing && (
              <div style={toBox(refusing.rect, bounds, scale)} className="pointer-events-none absolute z-20 flex items-end justify-center p-1">
                <span className="rounded border border-destructive bg-popover px-1.5 py-0.5 text-center text-xs text-destructive">
                  {drag.fits[refusing.id]?.reason}
                </span>
              </div>
            )}
          </>
        )}
      </div>
    </div>
  );
}
