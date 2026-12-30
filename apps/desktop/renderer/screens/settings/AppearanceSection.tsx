import { Switch } from "@/components/ui/switch";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { MODES, type ModeSetting } from "../../../shared/settings";
import { useSetting } from "../../hooks/useSettings";
import { SettingsCard, SettingsRow } from "./SettingsCard";

const MODE_LABEL: Record<ModeSetting, string> = { system: "System", light: "Light", dark: "Dark" };

export function AppearanceSection() {
  const [mode, setMode] = useSetting("mode");
  const [closeToTray, setCloseToTray] = useSetting("closeToTray");
  const [notifications, setNotifications] = useSetting("notifications");
  return (
    <SettingsCard title="Appearance and behaviour">
      <SettingsRow label="Appearance" hint="System follows your desktop.">
        <ToggleGroup type="single" variant="outline" value={mode} aria-label="Appearance"
          onValueChange={(v) => { if (v) setMode(v as ModeSetting); }}>
          {MODES.map((m) => <ToggleGroupItem key={m} value={m} className="px-4">{MODE_LABEL[m]}</ToggleGroupItem>)}
        </ToggleGroup>
      </SettingsRow>
      <SettingsRow id="close-to-tray" label="Close to tray" hint="Closing the window keeps the app running. Needs a visible tray icon.">
        <Switch id="close-to-tray" checked={closeToTray} onCheckedChange={setCloseToTray} />
      </SettingsRow>
      <SettingsRow id="notifications" label="Notifications" hint="Show a system notification when something finishes.">
        <Switch id="notifications" checked={notifications} onCheckedChange={setNotifications} />
      </SettingsRow>
    </SettingsCard>
  );
}
