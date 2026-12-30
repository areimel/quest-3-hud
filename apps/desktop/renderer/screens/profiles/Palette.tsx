import { useDraggable } from "@dnd-kit/core";
import { Plus } from "lucide-react";
import type { Profile } from "@quest3hud/schema/documents/profile";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuTrigger } from "@/components/ui/dropdown-menu";
import { cn } from "@/lib/utils";
import { fitsSomewhere, widgetRefusal } from "./fit";
import { SectionSubmenu } from "./menuParts";
import { widgetDescription, widgetIcon } from "./names";
import type { Command, DragSource, WidgetInfo } from "./types";

interface Props {
  profile: Profile;
  widgets: readonly WidgetInfo[];
  apply(command: Command): unknown;
}

export function Palette({ profile, widgets, apply }: Props) {
  return (
    <section aria-label="Widgets">
      <h2 className="mb-2 text-sm font-semibold">Widgets</h2>
      <ul className="grid grid-cols-[repeat(auto-fill,minmax(14rem,1fr))] gap-2">
        {widgets.map((widget) => <PaletteItem key={widget.id} profile={profile} widget={widget} apply={apply} />)}
      </ul>
    </section>
  );
}

function PaletteItem({ profile, widget, apply }: { profile: Profile; widget: WidgetInfo; apply(command: Command): unknown }) {
  const source: DragSource = { kind: "palette", widget: widget.id };
  const { setNodeRef, listeners, isDragging } = useDraggable({ id: `palette:${widget.id}`, data: source });
  const fits = fitsSomewhere(profile, widget.id);
  const Icon = widgetIcon(widget.id);

  return (
    <li className={cn("flex items-start gap-1 rounded-md border bg-card p-2", isDragging && "opacity-40")}>
      <div ref={setNodeRef} {...listeners} className="flex min-w-0 flex-1 cursor-grab touch-none gap-2">
        <Icon aria-hidden="true" className="mt-0.5 size-4 shrink-0 text-primary" />
        <div className="min-w-0">
          <p className="font-medium">{widget.name}</p>
          <p className="text-xs text-muted-foreground">{widgetDescription(widget.id)}</p>
          <p className="text-xs text-muted-foreground">Fits as: {widget.forms.map((f) => f.form.toLowerCase()).join(", ")}</p>
          {!fits && <p className="text-xs text-live">No room left in this profile</p>}
        </div>
      </div>
      <DropdownMenu>
        <DropdownMenuTrigger asChild>
          <Button variant="ghost" size="icon-xs" aria-label={`Add ${widget.name}`}><Plus /></Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent>
          <SectionSubmenu
            label="Add to…"
            refusal={(section) => widgetRefusal(profile, section, widget.id)}
            onPick={(section) => apply({ name: "profiles.addWidget", input: { profileId: profile.id, section, widget: widget.id } })}
          />
        </DropdownMenuContent>
      </DropdownMenu>
    </li>
  );
}
