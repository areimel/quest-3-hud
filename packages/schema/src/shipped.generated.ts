// GENERATED FILE. Do not edit by hand.
// Source: apps/vr/Assets/Hud/Resources/hud/profiles/*.json and themes/*.json, in file-name order.
// Regenerate from packages/schema with: pnpm exec tsx scripts/generate-shipped.ts
// The test in tests/shipped.test.ts fails when this file is out of date.

import type { FollowMode, SectionId, WidgetId, ThemeId } from "./contract.ts";

export interface ShippedWidgetRaw {
  widget: WidgetId;
  options?: Record<string, string>;
}

export interface ShippedGroupRaw {
  id: string;
  section: SectionId;
  widgets: ShippedWidgetRaw[];
}

/** A shipped profile as the file holds it: follow and options may omit fields the cleaning fills in. */
export interface ShippedProfileRaw {
  version: number;
  id: string;
  name: string;
  themeId: ThemeId;
  follow: {
    mode: FollowMode;
    swayStrength?: number;
    deadZoneDegrees: number;
    pitchDeadZoneDegrees?: number;
    easeSeconds: number;
    distance: number;
    scale: number;
  };
  groups: ShippedGroupRaw[];
}

export interface ShippedTheme {
  id: string;
  name: string;
  primary: string;
  accent: string;
  rail: string;
  live: string;
  alert: string;
  text: string;
  muted: string;
  halo: string;
  backplate: string;
  font: string;
  fontBold: string;
  fontScale: number;
  uppercaseTitles: boolean;
  titleSpacing: number;
  sizeCaption: number;
  sizeBody: number;
  sizeValue: number;
  sizeHero: number;
  railWidth: number;
  railOpacity: number;
  railTaper: number;
  railBreak: number;
  railSkew: number;
  railIdle: number;
  railDetail: string;
  haloWidth: number;
  haloOpacity: number;
  patchOpacity: number;
  patchFeather: number;
  patchOpacityBright: number;
  glowStrength: number;
  glowReach: number;
  emission: number;
  scanlineStrength: number;
  scanlinePitch: number;
  grain: number;
  fringe: number;
  pulseStrength: number;
  sliceShift: number;
  glassTint: string;
  glassOpacity: number;
  glassVignette: number;
  glassSmudge: number;
  rim: string;
  moteDensity: number;
  dialogTab: string;
  panelPattern: string;
  patternOpacity: number;
  barCore: number;
  segmentGap: number;
  controlHeight: number;
  rowHeight: number;
  gap: number;
  alertSeconds: number;
  backplateOpacity: number;
  strokeWidth: number;
  corner: string;
  cornerRadius: number;
  barSegments: number;
  enter: string;
  enterSeconds: number;
  enterStaggerSeconds: number;
}

export const shippedProfilesRaw: ShippedProfileRaw[] = [
  {
    version: 2,
    id: "workbench",
    name: "Workbench",
    themeId: "aegis",
    follow: {
      mode: "Sway",
      deadZoneDegrees: 30,
      easeSeconds: 0.4,
      distance: 1,
      scale: 1,
    },
    groups: [
      {
        id: "g-topcenter",
        section: "TopCenter",
        widgets: [
          {
            widget: "clock",
          },
        ],
      },
      {
        id: "g-topright",
        section: "TopRight",
        widgets: [
          {
            widget: "battery",
          },
        ],
      },
      {
        id: "g-left",
        section: "Left",
        widgets: [
          {
            widget: "notes",
            options: {
              list: "Bench",
            },
          },
        ],
      },
      {
        id: "g-right",
        section: "Right",
        widgets: [
          {
            widget: "resources",
          },
        ],
      },
      {
        id: "g-bottomcenter",
        section: "BottomCenter",
        widgets: [
          {
            widget: "timers",
          },
        ],
      },
    ],
  },
  {
    version: 2,
    id: "desk",
    name: "Desk",
    themeId: "phosphor",
    follow: {
      mode: "RoomPinned",
      deadZoneDegrees: 30,
      easeSeconds: 0.4,
      distance: 1,
      scale: 1,
    },
    groups: [
      {
        id: "g-topcenter",
        section: "TopCenter",
        widgets: [
          {
            widget: "clock",
          },
        ],
      },
      {
        id: "g-topright",
        section: "TopRight",
        widgets: [
          {
            widget: "timers",
            options: {
              mode: "Pomodoro",
            },
          },
        ],
      },
      {
        id: "g-right",
        section: "Right",
        widgets: [
          {
            widget: "notes",
            options: {
              list: "To-do",
            },
          },
        ],
      },
      {
        id: "g-bottomleft",
        section: "BottomLeft",
        widgets: [
          {
            widget: "battery",
          },
        ],
      },
    ],
  },
  {
    version: 2,
    id: "roam",
    name: "Roam",
    themeId: "neon-fault",
    follow: {
      mode: "Sway",
      deadZoneDegrees: 30,
      easeSeconds: 0.5,
      distance: 1,
      scale: 1,
    },
    groups: [
      {
        id: "g-status",
        section: "TopLeft",
        widgets: [
          {
            widget: "clock",
          },
          {
            widget: "battery",
          },
        ],
      },
      {
        id: "g-topcenter",
        section: "TopCenter",
        widgets: [
          {
            widget: "heading",
          },
        ],
      },
      {
        id: "g-topright",
        section: "TopRight",
        widgets: [
          {
            widget: "weather",
          },
        ],
      },
      {
        id: "g-left",
        section: "Left",
        widgets: [
          {
            widget: "notes",
            options: {
              list: "To-do",
            },
          },
        ],
      },
    ],
  },
];

export const shippedThemesRaw: ShippedTheme[] = [
  {
    id: "aegis",
    name: "Aegis",
    primary: "#8FD6D0",
    accent: "#C4F1EC",
    rail: "#84CBC5",
    live: "#F2B65A",
    alert: "#FF6A4D",
    text: "#E6F4F1",
    muted: "#8CAEAC",
    halo: "#0E1A1E",
    backplate: "#0E1A1E",
    font: "ChakraPetch-Medium",
    fontBold: "ChakraPetch-SemiBold",
    fontScale: 1,
    uppercaseTitles: false,
    titleSpacing: 0,
    sizeCaption: 14,
    sizeBody: 17,
    sizeValue: 26,
    sizeHero: 44,
    railWidth: 2.4,
    railOpacity: 0.9,
    railTaper: 36,
    railBreak: 8,
    railSkew: 0,
    railIdle: 0.35,
    railDetail: "Echo",
    haloWidth: 0.2,
    haloOpacity: 0.85,
    patchOpacity: 0.42,
    patchFeather: 36,
    patchOpacityBright: 0.8,
    glowStrength: 0.5,
    glowReach: 0.9,
    emission: 0.5,
    scanlineStrength: 0,
    scanlinePitch: 4,
    grain: 0,
    fringe: 0,
    pulseStrength: 0.25,
    sliceShift: 0,
    glassTint: "#8FD6D0",
    glassOpacity: 0.06,
    glassVignette: 0.25,
    glassSmudge: 0.03,
    rim: "Light",
    moteDensity: 0.2,
    dialogTab: "Left",
    panelPattern: "None",
    patternOpacity: 0.06,
    barCore: 0.7,
    segmentGap: 1.6,
    controlHeight: 32,
    rowHeight: 24,
    gap: 6,
    alertSeconds: 8,
    backplateOpacity: 0.78,
    strokeWidth: 1.5,
    corner: "Rounded",
    cornerRadius: 12,
    barSegments: 12,
    enter: "Sequence",
    enterSeconds: 0.35,
    enterStaggerSeconds: 0.07,
  },
  {
    id: "neon-fault",
    name: "Neon Fault",
    primary: "#EE8CFF",
    accent: "#F8D2FF",
    rail: "#D283E8",
    live: "#FFC247",
    alert: "#FF5A52",
    text: "#F8EEFC",
    muted: "#AD94BC",
    halo: "#170A1F",
    backplate: "#170A1F",
    font: "Rajdhani-Medium",
    fontBold: "Rajdhani-SemiBold",
    fontScale: 1.12,
    uppercaseTitles: false,
    titleSpacing: 0,
    sizeCaption: 14,
    sizeBody: 17,
    sizeValue: 28,
    sizeHero: 50,
    railWidth: 3.2,
    railOpacity: 0.9,
    railTaper: 6,
    railBreak: 26,
    railSkew: 40,
    railIdle: 0.3,
    railDetail: "Echo",
    haloWidth: 0.22,
    haloOpacity: 0.9,
    patchOpacity: 0.44,
    patchFeather: 34,
    patchOpacityBright: 0.85,
    glowStrength: 0.5,
    glowReach: 0.7,
    emission: 0.35,
    scanlineStrength: 0.08,
    scanlinePitch: 4,
    grain: 0.05,
    fringe: 2,
    pulseStrength: 0.4,
    sliceShift: 9,
    glassTint: "#EE8CFF",
    glassOpacity: 0.05,
    glassVignette: 0.3,
    glassSmudge: 0.03,
    rim: "Light",
    moteDensity: 0.2,
    dialogTab: "Right",
    panelPattern: "Halftone",
    patternOpacity: 0.1,
    barCore: 0.6,
    segmentGap: 2.4,
    controlHeight: 32,
    rowHeight: 24,
    gap: 6,
    alertSeconds: 8,
    backplateOpacity: 0.82,
    strokeWidth: 2,
    corner: "Notched",
    cornerRadius: 12,
    barSegments: 16,
    enter: "Glitch",
    enterSeconds: 0.15,
    enterStaggerSeconds: 0.03,
  },
  {
    id: "phosphor",
    name: "Phosphor",
    primary: "#72F29C",
    accent: "#D5FFE1",
    rail: "#5FD48B",
    live: "#FFC04D",
    alert: "#FF6B4A",
    text: "#BFFFD2",
    muted: "#66B882",
    halo: "#06130A",
    backplate: "#06130A",
    font: "IBMPlexMono-Medium",
    fontBold: "IBMPlexMono-SemiBold",
    fontScale: 0.96,
    uppercaseTitles: false,
    titleSpacing: 0,
    sizeCaption: 15,
    sizeBody: 17,
    sizeValue: 24,
    sizeHero: 40,
    railWidth: 2,
    railOpacity: 0.85,
    railTaper: 0,
    railBreak: 12,
    railSkew: 0,
    railIdle: 0.35,
    railDetail: "Scale",
    haloWidth: 0.18,
    haloOpacity: 0.85,
    patchOpacity: 0.4,
    patchFeather: 34,
    patchOpacityBright: 0.8,
    glowStrength: 0.45,
    glowReach: 1,
    emission: 0.3,
    scanlineStrength: 0.22,
    scanlinePitch: 4,
    grain: 0.08,
    fringe: 0.4,
    pulseStrength: 0.25,
    sliceShift: 0,
    glassTint: "#72F29C",
    glassOpacity: 0.06,
    glassVignette: 0.35,
    glassSmudge: 0.05,
    rim: "None",
    moteDensity: 0.1,
    dialogTab: "Left",
    panelPattern: "Checker",
    patternOpacity: 0.08,
    barCore: 0.5,
    segmentGap: 1.2,
    controlHeight: 30,
    rowHeight: 22,
    gap: 5,
    alertSeconds: 8,
    backplateOpacity: 0.85,
    strokeWidth: 1,
    corner: "Square",
    cornerRadius: 0,
    barSegments: 20,
    enter: "TypeOn",
    enterSeconds: 0.4,
    enterStaggerSeconds: 0.05,
  },
  {
    id: "iron-vigil",
    name: "Iron Vigil",
    primary: "#A6E05A",
    accent: "#D2F0AC",
    rail: "#92C54F",
    live: "#FFB347",
    alert: "#FF4A3A",
    text: "#E8F2D0",
    muted: "#7D9263",
    halo: "#0A1006",
    backplate: "#0A1006",
    font: "IBMPlexMono-Medium",
    fontBold: "IBMPlexMono-SemiBold",
    fontScale: 0.96,
    uppercaseTitles: true,
    titleSpacing: 0,
    sizeCaption: 14,
    sizeBody: 17,
    sizeValue: 26,
    sizeHero: 44,
    railWidth: 3.6,
    railOpacity: 0.95,
    railTaper: 12,
    railBreak: 18,
    railSkew: 0,
    railIdle: 0.35,
    railDetail: "Scale",
    haloWidth: 0.2,
    haloOpacity: 0.9,
    patchOpacity: 0.5,
    patchFeather: 36,
    patchOpacityBright: 0.8,
    glowStrength: 0.6,
    glowReach: 1,
    emission: 0.35,
    scanlineStrength: 0.28,
    scanlinePitch: 5,
    grain: 0.15,
    fringe: 0.8,
    pulseStrength: 0.45,
    sliceShift: 6,
    glassTint: "#A6E05A",
    glassOpacity: 0.1,
    glassVignette: 0.55,
    glassSmudge: 0.1,
    rim: "Heavy",
    moteDensity: 0.7,
    dialogTab: "Left",
    panelPattern: "Checker",
    patternOpacity: 0.14,
    barCore: 0.5,
    segmentGap: 2.4,
    controlHeight: 32,
    rowHeight: 24,
    gap: 6,
    alertSeconds: 8,
    backplateOpacity: 0.85,
    strokeWidth: 2.4,
    corner: "Notched",
    cornerRadius: 8,
    barSegments: 16,
    enter: "Glitch",
    enterSeconds: 0.15,
    enterStaggerSeconds: 0.03,
  },
  {
    id: "brass-survey",
    name: "Brass Survey",
    primary: "#F0A848",
    accent: "#F8D4A4",
    rail: "#D3943F",
    live: "#7FD8D2",
    alert: "#FF5A48",
    text: "#FBEBD0",
    muted: "#937958",
    halo: "#160E05",
    backplate: "#160E05",
    font: "ChakraPetch-Medium",
    fontBold: "ChakraPetch-SemiBold",
    fontScale: 1,
    uppercaseTitles: false,
    titleSpacing: 0,
    sizeCaption: 14,
    sizeBody: 17,
    sizeValue: 26,
    sizeHero: 44,
    railWidth: 2.8,
    railOpacity: 0.9,
    railTaper: 24,
    railBreak: 12,
    railSkew: 0,
    railIdle: 0.35,
    railDetail: "Scale",
    haloWidth: 0.2,
    haloOpacity: 0.85,
    patchOpacity: 0.5,
    patchFeather: 36,
    patchOpacityBright: 0.8,
    glowStrength: 0.45,
    glowReach: 0.8,
    emission: 0.3,
    scanlineStrength: 0.06,
    scanlinePitch: 5,
    grain: 0.06,
    fringe: 0,
    pulseStrength: 0.25,
    sliceShift: 0,
    glassTint: "#F0A848",
    glassOpacity: 0.08,
    glassVignette: 0.4,
    glassSmudge: 0.08,
    rim: "Heavy",
    moteDensity: 0.5,
    dialogTab: "Right",
    panelPattern: "Halftone",
    patternOpacity: 0.1,
    barCore: 0.65,
    segmentGap: 1.4,
    controlHeight: 32,
    rowHeight: 24,
    gap: 6,
    alertSeconds: 8,
    backplateOpacity: 0.8,
    strokeWidth: 1.5,
    corner: "Rounded",
    cornerRadius: 14,
    barSegments: 20,
    enter: "Sequence",
    enterSeconds: 0.35,
    enterStaggerSeconds: 0.07,
  },
];
