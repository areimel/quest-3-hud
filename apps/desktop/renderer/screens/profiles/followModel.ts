// The numeric follow settings of a profile: labels, slider steps and readouts. Their limits
// are the contract's.
import { limits } from "@quest3hud/schema/contract";

export type FollowKey = keyof typeof limits.follow;

export const followFields: { key: FollowKey; label: string; unit: string }[] = [
  { key: "distance", label: "Distance", unit: " m" },
  { key: "scale", label: "Size", unit: "×" },
  { key: "swayStrength", label: "Sway strength", unit: "" },
  { key: "deadZoneDegrees", label: "Head turn ignored", unit: "°" },
  { key: "pitchDeadZoneDegrees", label: "Head tilt ignored", unit: "°" },
  { key: "easeSeconds", label: "Catch-up time", unit: " s" },
];

export function sliderRange(key: FollowKey): { min: number; max: number; step: number } {
  const { min, max } = limits.follow[key];
  return { min, max, step: max - min > 10 ? 1 : 0.05 };
}

/** Without the tail that stepping in fractions leaves. */
export const tidy = (value: number): number => Math.round(value * 100) / 100;

export const modeName = (mode: string): string =>
  mode.replace(/(?<=[a-z])([A-Z])/g, (letter) => ` ${letter.toLowerCase()}`);
