import { Sidebar, SidebarContent, SidebarFooter, SidebarGroup, SidebarMenu, SidebarMenuButton, SidebarMenuItem, SidebarProvider } from "@/components/ui/sidebar";
import { StatusPill } from "../components/StatusPill";
import { useIsAsking } from "../screens/assistant/liveStore";
import { useLinkStatus } from "../hooks/useLinkStatus";
import { SCREENS, type ScreenDefinition } from "../screens/registry";

interface Props { current: string; onNavigate(screen: string): void }

/** The screens from the registry; those placed in the footer sit under the headset status. */
export function AppSidebar({ current, onNavigate }: Props) {
  const status = useLinkStatus();
  const asking = useIsAsking();
  const item = (s: ScreenDefinition) => (
    <SidebarMenuItem key={s.id}>
      <SidebarMenuButton
        isActive={s.id === current} aria-current={s.id === current ? "page" : undefined}
        className="relative h-9 font-display data-[active=true]:before:absolute data-[active=true]:before:inset-y-1.5 data-[active=true]:before:left-0 data-[active=true]:before:w-0.5 data-[active=true]:before:bg-signal"
        onClick={() => onNavigate(s.id)}>
        <s.icon />
        <span>{s.label}</span>
        {s.id === "assistant" && asking && (
          <span className="ml-auto size-2 rounded-full bg-live"><span className="sr-only">Needs your answer</span></span>
        )}
      </SidebarMenuButton>
    </SidebarMenuItem>
  );
  return (
    <SidebarProvider className="min-h-0 w-auto">
      <Sidebar collapsible="none" className="h-full w-56 border-r">
        <SidebarContent>
          <SidebarGroup>
            <nav aria-label="Screens">
              <SidebarMenu>{SCREENS.filter((s) => s.placement !== "footer").map(item)}</SidebarMenu>
            </nav>
          </SidebarGroup>
        </SidebarContent>
        <SidebarFooter className="border-t">
          <StatusPill status={status} onClick={() => onNavigate("headset")} />
          <SidebarMenu>{SCREENS.filter((s) => s.placement === "footer").map(item)}</SidebarMenu>
        </SidebarFooter>
      </Sidebar>
    </SidebarProvider>
  );
}
