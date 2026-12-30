import { Suspense, useEffect } from "react";
import { brand } from "../../shared/brand";
import { Skeleton } from "@/components/ui/skeleton";
import { Toaster } from "@/components/ui/sonner";
import { TooltipProvider } from "@/components/ui/tooltip";
import { useTheme } from "../hooks/useTheme";
import { SCREENS } from "../screens/registry";
import { AppSidebar } from "./AppSidebar";
import { CommandPalette } from "./CommandPalette";
import { ConfirmNotices } from "./ConfirmNotices";
import { ErrorBoundary } from "./ErrorBoundary";
import { NavigationSeq } from "./navigation";
import { ServiceBanner } from "./ServiceBanner";
import { TitleBar } from "./TitleBar";
import { useShell } from "./useShell";

/** The frame: title bar over a sidebar and the screen that is open. */
export function AppShell() {
  const resolved = useTheme();
  const { route, navigate, run, paletteOpen, setPaletteOpen } = useShell();
  const screen = SCREENS.find((s) => s.id === route.screen) ?? SCREENS[0];
  const Component = screen.component;

  useEffect(() => { document.title = `${screen.label} - ${brand.name}`; }, [screen.label]);

  return (
    <TooltipProvider>
      <div className="flex h-full flex-col">
        <TitleBar onPalette={() => setPaletteOpen(true)} />
        <ServiceBanner />
        <div className="flex min-h-0 flex-1">
          <AppSidebar current={screen.id} onNavigate={navigate} />
          <main className="min-w-0 flex-1 overflow-y-auto">
            <ErrorBoundary resetKey={screen.id} onHome={() => navigate(SCREENS[0].id)}>
              <Suspense fallback={<Skeleton className="m-8 h-40" />}>
                <NavigationSeq value={route.seq}>
                  <Component itemId={route.itemId} navigate={navigate} />
                </NavigationSeq>
              </Suspense>
            </ErrorBoundary>
          </main>
        </div>
      </div>
      <ConfirmNotices navigate={navigate} />
      <CommandPalette open={paletteOpen} onOpenChange={setPaletteOpen} onRun={run} />
      <Toaster theme={resolved} position="bottom-right" />
    </TooltipProvider>
  );
}
