// The outline and grip of a group of several widgets: drag it to move them together.
import { useDraggable } from "@dnd-kit/core";
import { GripHorizontal } from "lucide-react";
import { cn } from "@/lib/utils";
import type { Box } from "./geometry";
import type { GroupView } from "./groups";
import type { DragSource } from "./types";

interface Props {
  group: GroupView;
  box: Box;
  label: string;
  selected: boolean;
  onSelect(): void;
}

export function GroupHandle({ group, box, label, selected, onSelect }: Props) {
  const source: DragSource = { kind: "group", groupId: group.id, section: group.section };
  const { setNodeRef, listeners, isDragging } = useDraggable({ id: `group:${group.id}`, data: source });
  return (
    <>
      <div
        aria-hidden="true"
        style={box}
        className={cn("pointer-events-none absolute rounded-md border border-primary/40", selected && "border-2 border-ring", isDragging && "opacity-40")}
      />
      <button
        type="button"
        ref={setNodeRef}
        {...listeners}
        onClick={onSelect}
        aria-label={`Group ${label}`}
        aria-pressed={selected}
        title="Drag to move the group"
        style={{ left: box.left + box.width / 2 - 14, top: box.top + box.height - 8 }}
        className="absolute z-10 flex h-4 w-7 cursor-grab touch-none items-center justify-center rounded border bg-card outline-none focus-visible:ring-2 focus-visible:ring-ring aria-pressed:border-ring"
      >
        <GripHorizontal aria-hidden="true" className="size-3" />
      </button>
    </>
  );
}
