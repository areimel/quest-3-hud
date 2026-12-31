// Typed view of hud-contract.json. Numbers are read from the file; string lists are
// written out here so that they have literal types, and tests/contract.test.ts checks
// that they match the file.
import { z } from "zod";
import raw from "../hud-contract.json" with { type: "json" };

export const contract = raw;
export const protocol = raw.protocol;
export const PROTOCOL_VERSION: number = raw.protocol.version;
export const PROTOCOL_MIN_VERSION: number = raw.protocol.minVersion;
export const DEFAULT_PORT: number = raw.protocol.defaultPort;

/** `limits` and `addedByLink` of the contract, as one object. */
export const limits = { ...raw.limits, ...raw.addedByLink };

export const DOCUMENT_KINDS = ["profile", "notes", "timer", "weather", "prefs", "scan"] as const;
export type DocumentKind = (typeof DOCUMENT_KINDS)[number];

export const MESSAGE_TYPES = [
  "hello", "challenge", "auth", "welcome", "ping", "pong", "sync.manifest", "sync.docs",
  "sync.done", "sync.reject", "sync.ack", "pictures.want", "unpair", "error", "sensors.sub",
  "sensors.data", "sensors.align",
] as const;
export type MessageType = (typeof MESSAGE_TYPES)[number];

export const HANDSHAKE_MODES = ["pair-qr", "pair-code", "resume"] as const;
export type HandshakeMode = (typeof HANDSHAKE_MODES)[number];

export const ERROR_CODES = [
  "bad-message", "version-unsupported", "pairing-closed", "code-locked", "bad-proof", "unknown-device",
  "timeout", "too-large", "internal",
] as const;
export type ErrorCode = (typeof ERROR_CODES)[number];

export const REJECT_CODES = [
  "invalid", "limit", "id-mismatch", "conflict", "unknown-kind", "too-large", "storage-failed",
] as const;
export type RejectCode = (typeof REJECT_CODES)[number];

export const CLOSE_CODES = raw.protocol.closeCodes;

/** The two kinds of server a headset pairs with (section 12). */
export const PEER_KINDS = ["pc", "phone"] as const;
export type PeerKind = (typeof PEER_KINDS)[number];
/** The document kinds a phone holds (12.2). */
export const PHONE_DOCUMENT_KINDS = ["profile", "notes", "timer", "weather", "prefs"] as const satisfies readonly DocumentKind[];
export const SENSOR_GROUPS = ["location", "heading", "steps", "battery", "signal"] as const;
export type SensorGroup = (typeof SENSOR_GROUPS)[number];
export const LOCATION_RATES = ["live", "slow"] as const;
export type LocationRate = (typeof LOCATION_RATES)[number];
export const COMPASS_ACCURACIES = ["low", "medium", "high"] as const;
export type CompassAccuracy = (typeof COMPASS_ACCURACIES)[number];
export const PHONE_NETWORKS = ["none", "wifi", "cell"] as const;
export type PhoneNetwork = (typeof PHONE_NETWORKS)[number];
export const PHONE_GENERATIONS = ["2g", "3g", "4g", "5g"] as const;
export type PhoneGeneration = (typeof PHONE_GENERATIONS)[number];
/** Operations the Android app offers, by their names in `packages/core`. */
export const phoneOps: readonly string[] = raw.phoneOps;
/** Ranges and values of the fields of `sensors.data`, by group. */
export const sensorFields = raw.sensorFields;

export const TIMER_MODES = ["Countdown", "Stopwatch", "Pomodoro"] as const;
export const POMODORO_PHASES = ["Work", "Break"] as const;
export const TIMER_EVENT_KINDS = ["None", "CountdownFinished", "PomodoroPhaseChanged"] as const;
export const TEMPERATURE_UNITS = ["Celsius", "Fahrenheit"] as const;
export const FOLLOW_MODES = ["Lazy", "Locked", "RoomPinned", "Sway"] as const;
export const SECTION_IDS = [
  "TopLeft", "TopCenter", "TopRight", "Left", "Right", "BottomLeft", "BottomCenter", "BottomRight", "Centre",
] as const;
export const FLOW_AXES = ["Vertical", "Horizontal"] as const;
export const SECTION_ANCHORS = ["Left", "Right", "Top", "Bottom", "Centre"] as const;
export const DESCRIBE_STATUSES = ["None", "Pending", "Done", "Failed"] as const;
export const EFFECT_LEVELS = ["Off", "Low", "Full"] as const;

export type TimerMode = (typeof TIMER_MODES)[number];
export type PomodoroPhase = (typeof POMODORO_PHASES)[number];
export type TimerEventKind = (typeof TIMER_EVENT_KINDS)[number];
export type TemperatureUnit = (typeof TEMPERATURE_UNITS)[number];
export type FollowMode = (typeof FOLLOW_MODES)[number];
export type SectionId = (typeof SECTION_IDS)[number];
/** A section that may hold widget groups: any but the centre. */
export type PlaceableSectionId = Exclude<SectionId, "Centre">;
export type FlowAxis = (typeof FLOW_AXES)[number];
export type SectionAnchor = (typeof SECTION_ANCHORS)[number];
export type DescribeStatus = (typeof DESCRIBE_STATUSES)[number];
export type EffectLevel = (typeof EFFECT_LEVELS)[number];

export const timerModeSchema = z.enum(TIMER_MODES);
export const pomodoroPhaseSchema = z.enum(POMODORO_PHASES);
export const timerEventKindSchema = z.enum(TIMER_EVENT_KINDS);
export const temperatureUnitSchema = z.enum(TEMPERATURE_UNITS);
export const followModeSchema = z.enum(FOLLOW_MODES);
export const sectionIdSchema = z.enum(SECTION_IDS);
export const flowAxisSchema = z.enum(FLOW_AXES);
export const sectionAnchorSchema = z.enum(SECTION_ANCHORS);
export const describeStatusSchema = z.enum(DESCRIBE_STATUSES);
export const effectLevelSchema = z.enum(EFFECT_LEVELS);

/** Flags of the headset's `SlotSize`. */
export const SLOT_SIZE = raw.flagEnums.SlotSize;
export const SLOT_FORMS = ["Corner", "Edge", "Strip"] as const;
export type SlotForm = (typeof SLOT_FORMS)[number];

export const WIDGET_IDS = [
  "clock", "timers", "battery", "notes", "weather", "heading", "resources", "location",
  "motion", "phone",
] as const;
export type WidgetId = (typeof WIDGET_IDS)[number];

export interface Size {
  width: number;
  height: number;
}

export interface WidgetOption {
  /** What people read, where the key itself reads badly. */
  name?: string;
  /** "enum", "enumList" (several of `values`, comma-separated), "noteListName" or "integerString". */
  type: string;
  /** Only for types "enum" and "enumList". */
  values?: string[];
  /** Display names by value, where the value itself reads badly. */
  labels?: Record<string, string>;
  default: string;
  /** False for options that stay on each side, such as the notes page. */
  synced: boolean;
  meaning: string;
}

export interface WidgetDefinition {
  id: WidgetId;
  name: string;
  forms: SlotForm[];
  minSizes: Partial<Record<SlotForm, Size>>;
  options: Record<string, WidgetOption>;
}

export const widgets = raw.widgets as unknown as readonly WidgetDefinition[];
export const widgetFit = raw.widgetFit as { edgeFallsBackTo: SlotForm; rule: string };

export function getWidget(id: string): WidgetDefinition | undefined {
  return widgets.find((widget) => widget.id === id);
}

export interface Section {
  id: SectionId;
  form: SlotForm;
  yaw: number;
  pitch: number;
  width: number;
  height: number;
  flow: FlowAxis;
  anchor: SectionAnchor;
  overlayOnly: boolean;
}

export const layout = raw.layout;
export const sections = raw.layout.sections as readonly Section[];
export type EditorReason = keyof typeof raw.layout.editorReasons;
export const editorReasons: Readonly<Record<EditorReason, string>> = raw.layout.editorReasons;

export function getSection(id: SectionId): Section {
  const section = sections.find((candidate) => candidate.id === id);
  if (!section) throw new Error(`The contract has no section ${id}.`);
  return section;
}

export const THEME_IDS = ["aegis", "neon-fault", "phosphor", "iron-vigil", "brass-survey"] as const;
export type ThemeId = (typeof THEME_IDS)[number];
export const themeNames: Readonly<Record<ThemeId, string>> = raw.themes.names;
export const DEFAULT_THEME_ID = raw.themes.default as ThemeId;

export const SHIPPED_PROFILE_IDS = ["workbench", "desk", "roam"] as const;
export type ShippedProfileId = (typeof SHIPPED_PROFILE_IDS)[number];
export const DEFAULT_PROFILE_ID = raw.shippedProfiles.default as ShippedProfileId;

export function isShippedProfileId(id: string): boolean {
  // The headset compares profile ids ignoring case.
  return (SHIPPED_PROFILE_IDS as readonly string[]).includes(id.toLowerCase());
}

export const VISOR_MODE_IDS = ["standard", "scan"] as const;
export type VisorModeId = (typeof VISOR_MODE_IDS)[number];
export const DEFAULT_VISOR_MODE = raw.visorModes.default as VisorModeId;

/** Content as the apps first create it. Use the `default…` functions of `documents/*` for typed copies. */
export const defaults = raw.defaults;
