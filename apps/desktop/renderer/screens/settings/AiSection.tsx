import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { useOp } from "../../data/ops";
import { useService } from "../../data/useService";
import { keyVariable } from "./aiModel";
import { ModelRow } from "./ModelRow";
import { ProviderCard } from "./ProviderCard";
import { SettingsCard } from "./SettingsCard";

/** Why keys cannot be typed here, and what to do instead. */
function KeyNotice({ serviceRole, variables }: { serviceRole: "host" | "client" | null; variables: string }) {
  return (
    <div role="note" className="rounded-md border border-primary/40 p-3 select-text">
      {serviceRole === "client" ? (
        <>
          <p className="font-medium">Another program is running the companion service.</p>
          <p className="text-muted-foreground">
            It was started with <code className="font-mono">hud service</code> and cannot read keys saved in this app. Close that service (Ctrl+C in its terminal), then restart this app. Or set {variables} where the service runs and restart it.
          </p>
        </>
      ) : (
        <>
          <p className="font-medium">This computer cannot store keys encrypted.</p>
          <p className="text-muted-foreground">Set keys as environment variables instead, then restart the app: {variables}.</p>
        </>
      )}
    </div>
  );
}

export function AiSection() {
  const service = useService();
  const { data, error, refresh } = useOp("ai.providers");
  return (
    <SettingsCard title="AI providers">
      <p className="text-muted-foreground">Used to describe scans and by the assistant. Pictures, messages and the HUD data they need are sent to the provider you choose.</p>
      {error && (
        <div role="alert" className="flex flex-wrap items-center gap-2 text-destructive">
          <p>{error.message}</p>
          <Button size="sm" variant="outline" onClick={refresh}>Try again</Button>
        </div>
      )}
      {!data && !error && <Skeleton className="h-40" />}
      {data && (
        <>
          {service.state === "ready" && !service.canStoreKeys && (
            <KeyNotice serviceRole={service.serviceRole} variables={data.providers.map((p) => keyVariable(p.id)).join(", ")} />
          )}
          {data.providers.map((p) => <ProviderCard key={p.id} provider={p} canStoreKeys={service.canStoreKeys} />)}
          <ModelRow task="vision" providers={data.providers} saved={data.vision} />
          <ModelRow task="chat" providers={data.providers} saved={data.chat} />
        </>
      )}
    </SettingsCard>
  );
}
