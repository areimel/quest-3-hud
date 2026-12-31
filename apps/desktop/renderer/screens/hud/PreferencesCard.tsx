import { Switch } from "@/components/ui/switch";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { EFFECT_LEVELS, type EffectLevel } from "@quest3hud/schema/contract";
import { useMutation, useOp } from "../../data/ops";
import { SettingsCard, SettingsRow } from "../../components/SettingsCard";
import { LoadState } from "./LoadState";
import { PrefSlider } from "./PrefSlider";
import { ProfileRow } from "./ProfileRow";
import { levelFields, sliderFields, toggleFields } from "./prefsModel";

export function PreferencesCard() {
  const { data: prefs, error, loading, refresh } = useOp("prefs.get");
  const set = useMutation("prefs.set");
  return (
    <SettingsCard title="Preferences">
      {!prefs ? (
        <LoadState loading={loading} message={error?.message} retry={refresh} />
      ) : (
        <>
          <ProfileRow choose={(activeProfileId) => void set.run({ activeProfileId })} />
          {toggleFields.map((field) => (
            <SettingsRow key={field.key} id={`pref-${field.key}`} label={field.label} hint={field.hint}>
              <Switch
                id={`pref-${field.key}`}
                checked={prefs[field.key]}
                onCheckedChange={(on) => void set.run({ [field.key]: on })}
              />
            </SettingsRow>
          ))}
          {levelFields.map((field) => (
            <SettingsRow key={field.key} label={field.label} hint={field.hint}>
              <ToggleGroup
                type="single"
                variant="outline"
                aria-label={field.label}
                value={prefs[field.key]}
                onValueChange={(level) => level && void set.run({ [field.key]: level as EffectLevel })}
              >
                {EFFECT_LEVELS.map((level) => (
                  <ToggleGroupItem key={level} value={level}>{level}</ToggleGroupItem>
                ))}
              </ToggleGroup>
            </SettingsRow>
          ))}
          {sliderFields.map((field) => (
            <PrefSlider
              key={field.key}
              field={field}
              value={field.read(prefs)}
              save={(value) => set.run({ [field.key]: value })}
            />
          ))}
        </>
      )}
    </SettingsCard>
  );
}
