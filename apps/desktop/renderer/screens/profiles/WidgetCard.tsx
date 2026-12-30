import { useDraggable, useDroppable } from "@dnd-kit/core";
import type { ReactNode } from "react";
import { cn } from "@/lib/utils";
import type { Box } from "./geometry";
import type { WidgetView } from "./groups";
import { widgetIcon } from "./names";
import { optionSummary, type OptionInfo } from "./optionControl";
import type { DragSource, DropTarget } from "./types";

interface Props {
  view: WidgetView;
  box: Box;
  name: string;
  /** What the widget can be set to, for the words under its name. */
  optionInfo: readonly OptionInfo[];
  selected: boolean;
  onSelect(): void;
  menu: ReactNode;
}

export function WidgetCard({ view, box, name, optionInfo, selected, onSelect, menu }: Props) {
  const { groupId, index, section, widget, options } = view;
  const id = `${groupId}:${index}`;
  const source: DragSource = { kind: "widget", widget, options, groupId, index, section };
  const target: DropTarget = { kind: "card", section, groupId, index };
  const drag = useDraggable({ id: `widget:${id}`, data: source });
  const drop = useDroppable({ id: `card:${id}`, data: target });
  const Icon = widgetIcon(widget);
  const setting = optionSummary(optionInfo, view.options);

  return (
    <div
      ref={(node) => { drag.setNodeRef(node); drop.setNodeRef(node); }}
      style={{ left: box.left + 2, top: box.top + 2, width: box.width - 4, height: box.height - 4 }}
      className={cn(
        "absolute flex overflow-hidden rounded-md border bg-secondary text-secondary-foreground",
        selected && "border-ring ring-2 ring-ring",
        drop.isOver && !drag.isDragging && "border-primary",
        drag.isDragging && "opacity-40",
      )}
    >
      <button
        type="button"
        data-focus={`card:${id}`}
        {...drag.listeners}
        onClick={onSelect}
        aria-pressed={selected}
        className="flex min-w-0 flex-1 cursor-grab touch-none flex-col items-center justify-center gap-0.5 px-1 outline-none focus-visible:bg-accent"
      >
        <span className="flex max-w-full items-center gap-1.5">
          <Icon aria-hidden="true" className="size-4 shrink-0 text-primary" />
          <span className="truncate text-xs font-medium">{name}</span>
        </span>
        {setting && box.height > 56 && <span className="max-w-full truncate text-[11px] text-muted-foreground">{setting}</span>}
      </button>
      <span className="absolute top-0.5 right-0.5">{menu}</span>
    </div>
  );
}
