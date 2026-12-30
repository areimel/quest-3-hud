// The numeric follow settings of a profile: labels, slider steps and readouts. Their limits
// are the contract's.
import { limits } from "@quest3hud/schema/contract";

export type FollowKey = keyof typeof limits.follow;

/** `unit` is what is shown, `spoken` what a screen reader says: one and many. */
export const followFields: { key: FollowKey; label: string; unit: string; spoken?: [string, string] }[] = [
  { key: "distance", label: "Distance", unit: " m", spoken: ["metre", "metres"] },
  { key: "scale", label: "Size", unit: "×", spoken: ["times", "times"] },
  { key: "swayStrength", label: "Sway strength", unit: "" },
  { key: "deadZoneDegrees", label: "Head turn ignored", unit: "°", spoken: ["degree", "degrees"] },
  { key: "pitchDeadZoneDegrees", label: "Head tilt ignored", unit: "°", spoken: ["degree", "degrees"] },
  { key: "easeSeconds", label: "Catch-up time", unit: " s", spoken: ["second", "seconds"] },
];

export function sliderRange(key: FollowKey): { min: number; max: number; step: number } {
  const { min, max } = limits.follow[key];
  return { min, max, step: max - min > 10 ? 1 : 0.05 };
}

/** Without the tail that stepping in fractions leaves. */
export const tidy = (value: number): number => Math.round(value * 100) / 100;

export function valueText(key: FollowKey, value: number): string {
  const spoken = followFields.find((f) => f.key === key)?.spoken;
  const shown = tidy(value);
  return spoken ? `${shown} ${spoken[shown === 1 ? 0 : 1]}` : `${shown}`;
}

export const modeName = (mode: string): string =>
  mode.replace(/(?<=[a-z])([A-Z])/g, (letter) => ` ${letter.toLowerCase()}`);
