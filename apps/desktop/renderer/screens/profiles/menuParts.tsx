// Submenus shared by the widget and group menus.
import {
  DropdownMenuItem, DropdownMenuSub, DropdownMenuSubContent, DropdownMenuSubTrigger,
} from "@/components/ui/dropdown-menu";
import { PLACEABLE_SECTION_IDS } from "@quest3hud/schema/documents/profile";
import { sectionName } from "./names";
import type { SectionId } from "./types";

interface Props {
  label: string;
  /** The section it is already in, which is left out. */
  current?: SectionId;
  refusal(section: SectionId): string | null;
  onPick(section: SectionId): void;
}

/** Every section, those that would refuse greyed out with the reason. */
export function SectionSubmenu({ label, current, refusal, onPick }: Props) {
  return (
    <DropdownMenuSub>
      <DropdownMenuSubTrigger>{label}</DropdownMenuSubTrigger>
      <DropdownMenuSubContent className="max-w-72">
        {PLACEABLE_SECTION_IDS.filter((section) => section !== current).map((section) => {
          const reason = refusal(section);
          return (
            <DropdownMenuItem key={section} disabled={reason !== null} onSelect={() => onPick(section)} className="flex-col items-start gap-0">
              {sectionName(section)}
              {reason && <span className="text-xs">{reason}</span>}
            </DropdownMenuItem>
          );
        })}
      </DropdownMenuSubContent>
    </DropdownMenuSub>
  );
}
