// The visor, the palette and the inspector of one profile, inside one drag context.
import { DndContext, DragOverlay } from "@dnd-kit/core";
import { useMemo, useRef, useState } from "react";
import { useOp } from "../../data/ops";
import { useLatest } from "../../hooks/useLatest";
import { groupsOf } from "./groups";
import { HiddenWidgets } from "./HiddenWidgets";
import { Inspector } from "./Inspector";
import { groupName, widgetName } from "./names";
import { Palette } from "./Palette";
import { carrySelection, focusKeys } from "./selectionModel";
import type { Command, Layout, ProfileData, Selection, WidgetInfo } from "./types";
import { useDragDrop } from "./useDragDrop";
import { useFocusRestore } from "./useFocusRestore";
import { VisorCanvas } from "./VisorCanvas";

interface Props {
  data: ProfileData;
  layout: Layout;
  /** Resolves the new layout, or null when the edit was refused. */
  apply(command: Command): Promise<Layout | null>;
}

export function Editor({ data, layout, apply }: Props) {
  const { profile } = data;
  const { data: reference } = useOp("profiles.listWidgets", {}, { invalidatedBy: ["profiles", "notes"] });
  const widgets: readonly WidgetInfo[] = reference?.widgets ?? [];
  const groups = useMemo(() => groupsOf(layout), [layout]);
  const [selection, setSelection] = useState<Selection | null>(null);
  const root = useRef<HTMLDivElement>(null);
  const restoreFocus = useFocusRestore(root);
  const shown = useLatest(groups);
  // Edits move things, so the selection follows what it was on.
  const run = async (command: Command) => {
    const before = shown.current;
    const reply = await apply(command);
    if (!reply) return null;
    const after = groupsOf(reply);
    setSelection((selected) => carrySelection(selected, command, before, after));
    return focusKeys(command, before, after);
  };
  // Menus and buttons also get focus back; a drag is done with the pointer and does not.
  const edit = async (command: Command) => {
    const keys = await run(command);
    if (keys) restoreFocus(keys);
  };
  const drag = useDragDrop(profile.id, layout, groups, run);
  const { source } = drag.state;
  const held = source?.kind === "group" ? groups.find((g) => g.id === source.groupId) : undefined;
  const parts = { profile, groups, widgets, apply: edit };

  return (
    <DndContext {...drag.context}>
      <div ref={root} className="grid items-start gap-4 @4xl:grid-cols-[minmax(0,1fr)_17rem]">
        <div className="contents @4xl:flex @4xl:min-w-0 @4xl:flex-col @4xl:gap-4">
          <div className="order-1 flex min-w-0 flex-col gap-4">
            <VisorCanvas {...parts} layout={layout} drag={drag.state} selection={selection} onSelect={setSelection} />
            <HiddenWidgets {...parts} onSelect={setSelection} />
          </div>
          <div className="order-3 min-w-0">
            <Palette profile={profile} widgets={widgets} apply={edit} />
          </div>
        </div>
        <Inspector {...parts} selection={selection} onSelect={setSelection} />
      </div>
      <DragOverlay dropAnimation={null}>
        {source && (
          <div className="w-max rounded-md border border-ring bg-popover px-3 py-1.5 text-xs font-medium shadow-md">
            {source.kind === "group" ? held && groupName(widgets, held) : widgetName(widgets, source.widget)}
          </div>
        )}
      </DragOverlay>
    </DndContext>
  );
}
