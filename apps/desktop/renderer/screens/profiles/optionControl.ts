// How a widget option from `profiles.listWidgets` is edited.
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
