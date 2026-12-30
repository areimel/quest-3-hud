import { useRef, type ReactNode } from "react";
import {
  DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuRadioGroup, DropdownMenuRadioItem,
  DropdownMenuSeparator, DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";

interface Props {
  label: string;
  isCheckbox: boolean;
  first: boolean;
  last: boolean;
  onKind(isCheckbox: boolean): void;
  onMove(step: -1 | 1): void;
  onRemove(): void;
  /** The button that opens the menu. */
  children: ReactNode;
}

export function LineMenu({ label, isCheckbox, first, last, onKind, onMove, onRemove, children }: Props) {
  // An action is run after the menu has closed, so that the menu does not take the cursor back.
  const chosen = useRef<(() => void) | null>(null);
  const pick = (action: () => void) => () => { chosen.current = action; };
  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>{children}</DropdownMenuTrigger>
      <DropdownMenuContent
        align="end"
        aria-label={`${label} options`}
        onCloseAutoFocus={(event) => {
          const action = chosen.current;
          chosen.current = null;
          if (!action) return;
          event.preventDefault();
          action();
        }}
      >
        <DropdownMenuRadioGroup value={isCheckbox ? "box" : "plain"}>
          <DropdownMenuRadioItem value="box" onSelect={pick(() => onKind(true))}>Tick box</DropdownMenuRadioItem>
          <DropdownMenuRadioItem value="plain" onSelect={pick(() => onKind(false))}>Plain line</DropdownMenuRadioItem>
        </DropdownMenuRadioGroup>
        <DropdownMenuSeparator />
        <DropdownMenuItem disabled={first} onSelect={pick(() => onMove(-1))}>Move up</DropdownMenuItem>
        <DropdownMenuItem disabled={last} onSelect={pick(() => onMove(1))}>Move down</DropdownMenuItem>
        <DropdownMenuItem variant="destructive" onSelect={pick(onRemove)}>Remove line</DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
