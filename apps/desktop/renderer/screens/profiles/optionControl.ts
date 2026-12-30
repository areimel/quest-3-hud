// How a widget option from `profiles.listWidgets` is edited.
import { identityOf, widgetAt, type GroupView, type WidgetView } from "./groups";
import type { WidgetInfo } from "./types";

export type OptionInfo = WidgetInfo["options"][number];

/** Stands for "not set" in a select, which cannot hold an empty value. */
export const UNSET = "__unset";

export type OptionControl =
  | { kind: "select"; value: string; choices: { value: string; label: string }[] }
  | { kind: "text"; value: string }
  | { kind: "multiple"; choices: { value: string; label: string; checked: boolean; locked: boolean }[] };

const choiceLabel = (option: OptionInfo, value: string): string => option.labels?.[value] ?? value;

/** The value as the contract spells it. The headset ignores case and spaces too. */
const known = (values: readonly string[], text: string): string | undefined =>
  values.find((value) => value.toLowerCase() === text.trim().toLowerCase());

/** The ids a multiple option stands for, unknown ones ignored. None named means all of them. */
function chosen(values: readonly string[], stored: string | undefined): readonly string[] {
  const named = [...new Set((stored ?? "").split(",").flatMap((id) => known(values, id) ?? []))];
  return named.length > 0 ? named : values;
}

/** The value to store after ticking or unticking one id: in the contract's order, "" for all. */
export function toggleChoice(option: OptionInfo, stored: string | undefined, id: string, ticked: boolean): string {
  const values = option.values ?? [];
  const before = chosen(values, stored);
  const after = values.filter((value) => (value === id ? ticked : before.includes(value)));
  if (after.length === 0) return before.join(",");
  return after.length === values.length ? "" : after.join(",");
}

/** The stored options of a placed widget, as words. */
export function optionSummary(options: readonly OptionInfo[], stored: Record<string, string>): string {
  return Object.entries(stored)
    .map(([key, value]) => {
      const option = options.find((o) => o.key === key);
      if (!option?.multiple) return value;
      return chosen(option.values ?? [], value).map((id) => choiceLabel(option, id)).join(", ");
    })
    .join(", ");
}

export function optionControl(option: OptionInfo, stored: string | undefined): OptionControl {
  if (!option.values) return { kind: "text", value: stored ?? "" };
  if (option.multiple) {
    const ticked = chosen(option.values, stored);
    return {
      kind: "multiple",
      choices: option.values.map((value) => ({
        value,
        label: choiceLabel(option, value),
        checked: ticked.includes(value),
        // The last one stays: nothing ticked would be stored as "", which means all.
        locked: ticked.length === 1 && ticked[0] === value,
      })),
    };
  }
  const value = stored && (known(option.values, stored) ?? stored);
  const choices = [
    { value: UNSET, label: "Default" },
    ...option.values.map((value) => ({ value, label: choiceLabel(option, value) })),
  ];
  // A list that has since been deleted or renamed still shows what the profile names.
  if (value && !option.values.includes(value)) choices.push({ value, label: `${value} (missing)` });
  return { kind: "select", value: value || UNSET, choices };
}

/** The value `profiles.setWidgetOption` takes: empty removes the option. */
export const optionInput = (choice: string): string => (choice === UNSET ? "" : choice);

export const optionLabel = ({ key, name }: OptionInfo): string => name ?? key.charAt(0).toUpperCase() + key.slice(1);

/**
 * Whether a value typed for `started` may still be saved: the widget at its place must be the
 * same one. `sent` holds what was saved already, which the widget may show by now.
 */
export function canSaveOption(started: WidgetView, groups: readonly GroupView[], key: string, sent: readonly string[]): boolean {
  const now = widgetAt(groups, started.groupId, started.index);
  if (!now || identityOf(now, [key]) !== identityOf(started, [key])) return false;
  const value = now.options[key] ?? "";
  return value === (started.options[key] ?? "") || sent.includes(value);
}
