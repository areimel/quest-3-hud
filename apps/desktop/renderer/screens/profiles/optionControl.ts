// How a widget option from `profiles.listWidgets` is edited.
import { identityOf, widgetAt, type GroupView, type WidgetView } from "./groups";
import type { WidgetInfo } from "./types";

export type OptionInfo = WidgetInfo["options"][number];

/** Stands for "not set" in a select, which cannot hold an empty value. */
export const UNSET = "__unset";

export type OptionControl =
  | { kind: "select"; value: string; choices: { value: string; label: string }[] }
  | { kind: "text"; value: string };

export function optionControl(option: OptionInfo, stored: string | undefined): OptionControl {
  if (!option.values) return { kind: "text", value: stored ?? "" };
  const choices = [
    { value: UNSET, label: "Default" },
    ...option.values.map((value) => ({ value, label: value })),
  ];
  // A list that has since been deleted or renamed still shows what the profile names.
  if (stored && !option.values.includes(stored)) choices.push({ value: stored, label: `${stored} (missing)` });
  return { kind: "select", value: stored || UNSET, choices };
}

/** The value `profiles.setWidgetOption` takes: empty removes the option. */
export const optionInput = (choice: string): string => (choice === UNSET ? "" : choice);

export const optionLabel = (key: string): string => key.charAt(0).toUpperCase() + key.slice(1);

/**
 * Whether a value typed for `started` may still be saved: the widget at its place must be the
 * same one. `sent` holds what was saved already, which the widget may show by now.
 */
export function canSaveOption(started: WidgetView, groups: readonly GroupView[], key: string, sent: readonly string[]): boolean {
  const now = widgetAt(groups, started.groupId, started.index);
  if (!now || identityOf(now, key) !== identityOf(started, key)) return false;
  const value = now.options[key] ?? "";
  return value === (started.options[key] ?? "") || sent.includes(value);
}
