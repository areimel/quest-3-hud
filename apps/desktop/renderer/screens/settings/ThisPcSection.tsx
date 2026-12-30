import { limits } from "@quest3hud/schema/contract";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Skeleton } from "@/components/ui/skeleton";
import { Switch } from "@/components/ui/switch";
import { useMutation, useOp } from "../../data/ops";
import { useDraft } from "../../data/useDraft";
import { SettingsCard, SettingsRow } from "./SettingsCard";

function NameField({ name, save }: { name: string; save(name: string): Promise<unknown> }) {
  const draft = useDraft(name, save);
  return (
    <Input id="pc-name" className="w-64" maxLength={limits.deviceNameMaxLength} placeholder="The computer's own name"
      value={draft.value} onChange={(e) => draft.set(e.target.value)} {...draft.bind} />
  );
}

export function ThisPcSection() {
  const { data, error, refresh } = useOp("settings.get");
  const set = useMutation("settings.set");
  return (
    <SettingsCard title="This PC">
      {error && !data && (
        <div role="alert" className="flex flex-wrap items-center gap-2 text-destructive">
          <p>{error.message}</p>
          <Button size="sm" variant="outline" onClick={refresh}>Try again</Button>
        </div>
      )}
      {!data && !error && <Skeleton className="h-20" />}
      {data && (
        <>
          <SettingsRow id="pc-name" label="Name" hint="Shown on the headset when pairing.">
            <NameField name={data.pcName} save={(pcName) => set.run({ pcName })} />
          </SettingsRow>
          <SettingsRow id="link-at-launch" label="Start the link when the app starts" hint="Once a headset is paired, the link always starts.">
            <Switch id="link-at-launch" checked={data.startLinkAtLaunch} onCheckedChange={(startLinkAtLaunch) => void set.run({ startLinkAtLaunch })} />
          </SettingsRow>
        </>
      )}
    </SettingsCard>
  );
}
