import { Copy, Minus, Square, X, type LucideIcon } from "lucide-react";
import { cn } from "@/lib/utils";
import { useWindowFrame } from "../hooks/useWindowFrame";
import { fire } from "./ipcSafe";

/** Minimize, maximize or restore, and close, for the frameless window. Mac keeps its own traffic lights. */
export function WindowControls() {
  const { maximized } = useWindowFrame();
  const button = (label: string, Icon: LucideIcon, action: "minimize" | "toggleMaximize" | "close", extra?: string) => (
    <button type="button" title={label} aria-label={label}
      className={cn("flex w-11 items-center justify-center hover:bg-accent hover:text-accent-foreground focus-visible:bg-accent", extra)}
      onClick={() => fire(() => window.app.invoke("window:run", action), "Running a window action")}>
      <Icon className="size-4" />
    </button>
  );
  return (
    <div className="flex self-stretch border-l [-webkit-app-region:no-drag]">
      {button("Minimize", Minus, "minimize")}
      {button(maximized ? "Restore" : "Maximize", maximized ? Copy : Square, "toggleMaximize")}
      {button("Close", X, "close", "hover:bg-destructive hover:text-background")}
    </div>
  );
}
