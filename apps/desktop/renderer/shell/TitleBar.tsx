import { Monitor, Moon, Search, Sun } from "lucide-react";
import { brand } from "../../shared/brand";
import { SHELL_COMMANDS, formatKey } from "../../shared/commands";
import type { ModeSetting } from "../../shared/settings";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuRadioGroup, DropdownMenuRadioItem, DropdownMenuTrigger } from "@/components/ui/dropdown-menu";
import { VisorMark } from "../components/VisorMark";
import { useSetting } from "../hooks/useSettings";
import { useWindowFrame } from "../hooks/useWindowFrame";
import { WindowControls } from "./WindowControls";

const MODE_ICON = { system: Monitor, light: Sun, dark: Moon };
const paletteKey = SHELL_COMMANDS.find((c) => c.id === "shell.palette")?.accelerator;

/** In-page header that is the window frame: drag region, command search, appearance and window controls. */
export function TitleBar({ onPalette }: { onPalette(): void }) {
  const { fullscreen, focused } = useWindowFrame();
  const [mode, setMode] = useSetting("mode");
  const mac = window.app.platform === "darwin";
  const ModeIcon = MODE_ICON[mode];
  return (
    <header className={cn(
      "flex h-11 shrink-0 items-center gap-2 border-b bg-sidebar pl-3 [-webkit-app-region:drag]",
      mac && "pl-20", !focused && "text-muted-foreground",
    )}>
      <VisorMark className="h-4 w-7 text-primary" />
      <span className="font-display text-sm font-semibold tracking-wide">{brand.name}</span>
      <div className="ml-auto flex items-center gap-1 pr-2 [-webkit-app-region:no-drag]">
        <Button variant="outline" size="sm" className="w-56 justify-start text-muted-foreground" onClick={onPalette}>
          <Search />
          <span>Search commands</span>
          {paletteKey && <kbd className="ml-auto font-mono text-xs">{formatKey(paletteKey, mac)}</kbd>}
        </Button>
        <DropdownMenu>
          <DropdownMenuTrigger asChild>
            <Button variant="ghost" size="icon-sm" aria-label="Appearance"><ModeIcon /></Button>
          </DropdownMenuTrigger>
          <DropdownMenuContent align="end">
            <DropdownMenuRadioGroup value={mode} onValueChange={(v) => setMode(v as ModeSetting)}>
              <DropdownMenuRadioItem value="dark">Dark</DropdownMenuRadioItem>
              <DropdownMenuRadioItem value="light">Light</DropdownMenuRadioItem>
              <DropdownMenuRadioItem value="system">System</DropdownMenuRadioItem>
            </DropdownMenuRadioGroup>
          </DropdownMenuContent>
        </DropdownMenu>
      </div>
      {!mac && !fullscreen && <WindowControls />}
    </header>
  );
}
