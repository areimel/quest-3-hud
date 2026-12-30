import { useDraft } from "../../data/useDraft";
import { SettingsRow } from "../../components/SettingsCard";
import type { SliderField } from "./prefsModel";

interface Props {
  field: SliderField;
  value: number;
  save(value: number): Promise<unknown>;
}

export function PrefSlider({ field, value, save }: Props) {
  const draft = useDraft(value, save);
  const id = `pref-${field.key}`;
  return (
    <SettingsRow id={id} label={field.label} hint={field.hint}>
      <input
        id={id}
        type="range"
        className="w-48 accent-primary"
        min={field.min}
        max={field.max}
        step={field.step}
        value={draft.value}
        aria-valuetext={field.format(draft.value)}
        onChange={(e) => draft.set(Number(e.target.value))}
        onPointerUp={draft.flush}
        {...draft.bind}
      />
      <output htmlFor={id} className="w-36 text-right font-mono text-sm whitespace-nowrap tabular-nums">{field.format(draft.value)}</output>
    </SettingsRow>
  );
}
