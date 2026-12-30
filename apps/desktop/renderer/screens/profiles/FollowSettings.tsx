import { FOLLOW_MODES, type FollowMode } from "@quest3hud/schema/contract";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { Slider } from "@/components/ui/slider";
import { useDraft } from "../../data/useDraft";
import { useMutation } from "../../data/ops";
import { followFields, modeName, sliderRange, tidy, valueText, type FollowKey } from "./followModel";
import type { ProfileData } from "./types";

export function FollowSettings({ profile }: { profile: ProfileData["profile"] }) {
  const set = useMutation("profiles.setFollow");
  const profileId = profile.id;
  return (
    <div className="flex flex-col gap-3">
      <div className="flex flex-col gap-1">
        <Label htmlFor="follow-mode">Follow mode</Label>
        <Select value={profile.follow.mode} onValueChange={(mode) => set.run({ profileId, mode: mode as FollowMode })}>
          <SelectTrigger id="follow-mode" className="w-full"><SelectValue /></SelectTrigger>
          <SelectContent>
            {FOLLOW_MODES.map((mode) => <SelectItem key={mode} value={mode}>{modeName(mode)}</SelectItem>)}
          </SelectContent>
        </Select>
      </div>
      {followFields.map((field) => (
        <Setting
          key={`${profileId}:${field.key}`}
          label={field.label}
          unit={field.unit}
          name={field.key}
          value={profile.follow[field.key]}
          save={(value) => set.run({ profileId, [field.key]: value })}
        />
      ))}
    </div>
  );
}

interface SettingProps {
  name: FollowKey;
  label: string;
  unit: string;
  value: number;
  save(value: number): Promise<unknown>;
}

function Setting({ name, label, unit, value, save }: SettingProps) {
  const draft = useDraft(value, save);
  return (
    <div className="flex flex-col gap-1.5" {...draft.bind}>
      <div className="flex justify-between gap-2">
        <span>{label}</span>
        <span className="font-mono text-xs text-muted-foreground">{tidy(draft.value)}{unit}</span>
      </div>
      <Slider
        aria-label={label}
        aria-valuetext={valueText(name, draft.value)}
        {...sliderRange(name)}
        value={[draft.value]}
        onValueChange={([next]) => next !== undefined && draft.set(tidy(next))}
        onValueCommit={() => draft.flush()}
      />
    </div>
  );
}
