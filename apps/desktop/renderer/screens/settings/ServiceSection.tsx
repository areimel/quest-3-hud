import { useOp } from "../../data/ops";
import { useService } from "../../data/useService";
import { SettingsCard, SettingsRow } from "../../components/SettingsCard";

const Value = ({ children }: { children: string }) => <span className="font-mono text-xs break-all text-muted-foreground select-text">{children}</span>;

function status({ state, serviceRole }: ReturnType<typeof useService>): string {
  if (state === "starting") return "Starting…";
  if (state === "unavailable") return "Unavailable";
  return serviceRole === "client" ? "Connected to a service run by another program" : "This app is running it";
}

export function ServiceSection() {
  const service = useService();
  const { data } = useOp("settings.paths", service.state === "ready" ? {} : null);
  return (
    <SettingsCard title="Companion service">
      <SettingsRow label="Status"><span className="text-muted-foreground">{status(service)}</span></SettingsRow>
      {data && (
        <>
          <SettingsRow label="HUD data" hint="Profiles, notes, scans and keys."><Value>{data.data}</Value></SettingsRow>
          <SettingsRow label="Log"><Value>{data.log}</Value></SettingsRow>
          <SettingsRow label="Socket"><Value>{data.socket}</Value></SettingsRow>
        </>
      )}
    </SettingsCard>
  );
}
