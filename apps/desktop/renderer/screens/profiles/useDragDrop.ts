// The drag in progress: asks every section whether it would take what is held, and runs the drop.
import { useEffect, useRef, useState } from "react";
import {
  PointerSensor, useSensor, useSensors,
  type CollisionDetection, type DragEndEvent, type DragOverEvent, type DragStartEvent,
} from "@dnd-kit/core";
import { SECTION_IDS } from "@quest3hud/schema/contract";
import { toast } from "sonner";
import { invokeOp } from "../../data/ops";
import { useLatest } from "../../hooks/useLatest";
import { dropCommand, fitSubject, needsFit, stillHeld } from "./dropModel";
import { createFitCache, type Fit } from "./fitCache";
import { pickTarget } from "./geometry";
import type { GroupView } from "./groups";
import type { Command, DragSource, DropTarget, Layout, SectionId } from "./types";

/** A short wait, so that a drag let go at once asks nothing. */
const ASK_AFTER_MS = 80;

const underPointer: CollisionDetection = ({ pointerCoordinates, droppableContainers, droppableRects }) => {
  if (!pointerCoordinates) return [];
  const areas = droppableContainers.flatMap(({ id }) => {
    const box = droppableRects.get(id);
    return box ? [{ id, box }] : [];
  });
  const id = pickTarget(pointerCoordinates, areas);
  return id === null ? [] : [{ id }];
};

export interface DragState {
  source: DragSource | null;
  /** The section under the pointer. */
  over: SectionId | null;
  /** Answers so far; a section without one is still being asked. */
  fits: Partial<Record<SectionId, Fit>>;
}

export function useDragDrop(
  profileId: string,
  layout: Layout,
  groups: readonly GroupView[],
  apply: (command: Command) => unknown,
) {
  const [source, setSource] = useState<DragSource | null>(null);
  const [over, setOver] = useState<SectionId | null>(null);
  const [fits, setFits] = useState<DragState["fits"]>({});
  const [cache] = useState(() => createFitCache((question) => invokeOp("profiles.checkFit", question)));
  const sensors = useSensors(useSensor(PointerSensor, { activationConstraint: { distance: 4 } }));
  const seen = useRef(layout);
  const shown = useLatest(groups);

  useEffect(() => {
    if (seen.current !== layout) {
      seen.current = layout;
      cache.clear();
    }
    setFits({});
    if (!source) return;
    let live = true;
    const timer = setTimeout(() => {
      for (const section of SECTION_IDS) {
        const question = { profileId, section, ...fitSubject(source) };
        cache.get(question).then(
          (fit) => live && setFits((all) => ({ ...all, [section]: needsFit(source, { kind: "section", section }) ? fit : { fits: true, reason: null } })),
          () => {},   // no mark; the drop itself will report the failure
        );
      }
    }, ASK_AFTER_MS);
    return () => {
      live = false;
      clearTimeout(timer);
    };
  }, [source, layout, profileId, cache]);

  async function drop(held: DragSource, target: DropTarget): Promise<void> {
    if (needsFit(held, target)) {
      try {
        const fit = await cache.get({ profileId, section: target.section, ...fitSubject(held) });
        if (!fit.fits) {
          if (fit.reason) toast.error(fit.reason, { id: fit.reason });
          return;
        }
      } catch {
        // The operation checks again and says why.
      }
    }
    // The headset may have changed the layout since the drag began.
    if (!stillHeld(held, shown.current)) {
      toast.error("The layout changed, so nothing was moved.", { id: "layout-changed" });
      return;
    }
    const command = dropCommand(profileId, held, target, shown.current);
    if (command) await apply(command);
  }

  const end = () => {
    setSource(null);
    setOver(null);
  };
  return {
    state: { source, over, fits } satisfies DragState,
    context: {
      sensors,
      collisionDetection: underPointer,
      onDragStart: (e: DragStartEvent) => setSource(e.active.data.current as DragSource),
      onDragOver: (e: DragOverEvent) => setOver((e.over?.data.current as DropTarget | undefined)?.section ?? null),
      onDragCancel: end,
      onDragEnd: (e: DragEndEvent) => {
        const target = e.over?.data.current as DropTarget | undefined;
        if (source && target) void drop(source, target);
        end();
      },
    },
  };
}
