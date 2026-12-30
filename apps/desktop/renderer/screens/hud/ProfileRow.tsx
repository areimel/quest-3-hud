import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { useOp } from "../../data/ops";
import { SettingsRow } from "../../components/SettingsCard";

export function ProfileRow({ choose }: { choose(profileId: string): void }) {
  const { data, error, refresh } = useOp("profiles.list");
  const active = data?.profiles.find((profile) => profile.active)?.id ?? "";
  return (
    <SettingsRow id="pref-profile" label="Active profile" hint="The layout the headset shows. Changing it switches the headset.">
      {error && !data ? (
        <button type="button" className="text-sm text-destructive underline" onClick={refresh}>
          {error.message} Try again
        </button>
      ) : (
        <Select value={active} onValueChange={choose} disabled={!data}>
          <SelectTrigger id="pref-profile" className="w-48"><SelectValue placeholder="Loading" /></SelectTrigger>
          <SelectContent>
            {data?.profiles.map((profile) => <SelectItem key={profile.id} value={profile.id}>{profile.name}</SelectItem>)}
          </SelectContent>
        </Select>
      )}
    </SettingsRow>
  );
}
