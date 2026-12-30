import { Switch } from "@/components/ui/switch";
import { useMutation, useOp } from "../../data/ops";
import { SettingsCard, SettingsRow } from "../../components/SettingsCard";
import { LoadState } from "./LoadState";
import { PrefSlider } from "./PrefSlider";
import { ProfileRow } from "./ProfileRow";
import { sliderFields, toggleFields } from "./prefsModel";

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
