// Which control edits which preference. Limits come from the contract, as `prefs.set` takes them.
import { limits } from "@quest3hud/schema/contract";
import type { Prefs } from "@quest3hud/schema/documents/prefs";

export const toggleFields = [
  { key: "use24Hour", label: "24-hour clock", hint: "The clock widget shows 14:00 instead of 2:00 pm." },
  { key: "brightRoom", label: "Bright room", hint: "A darker patch behind text, easier to read in strong light." },
  { key: "effectsEnabled", label: "Effects", hint: "Animations and visor sway. Off locks the HUD rigidly to your head." },
  { key: "soundEnabled", label: "Sound", hint: "Alerts beep." },
] as const;

export type ToggleKey = (typeof toggleFields)[number]["key"];

/** Each takes one of the contract's effect levels. */
export const levelFields = [
  { key: "glow", label: "Glow", hint: "A soft light around text and shapes." },
  { key: "displayTexture", label: "Display texture", hint: "Scanlines, grain and colour fringing." },
  { key: "glass", label: "Glass", hint: "Tinted visor glass and the helmet rim." },
  { key: "motes", label: "Motes", hint: "Drifting specks near the edge of the view." },
] as const;

export interface SliderField {
  key: "brightness" | "curveRadius";
  label: string;
  hint: string;
  min: number;
  max: number;
  step: number;
  format(value: number): string;
  read(prefs: Prefs): number;
}

/** The names the headset's own settings page gives the curve. */
function curveName(radius: number): string {
  if (radius >= 0.899) return "Gentle";
  return radius >= 0.749 ? "Medium" : "Tight";
}

export const sliderFields: readonly SliderField[] = [
  {
    key: "brightness",
    label: "Brightness",
    hint: "How bright the whole HUD is drawn.",
    ...limits.prefs.brightness,
    step: 0.05,
    format: (value) => `${Math.round(value * 100)}%`,
    read: (prefs) => prefs.brightness,
  },
  {
    key: "curveRadius",
    label: "Visor curve radius",
    hint: "A smaller radius bends the visor more around you.",
    ...limits.prefs.curveRadius,
    step: 0.05,
    format: (value) => `${curveName(value)}, ${value.toFixed(2)} m`,
    read: (prefs) => prefs.visor.curveRadius,
  },
];
