// The sensor messages a phone and the headset exchange (docs/companion/protocol.md, 12.5).
// Pure, like messages.ts, which adds them to the message union. A schema error is never quoted or
// logged: its input holds sensor values.
import { z } from "zod";
import {
  COMPASS_ACCURACIES, LOCATION_RATES, PHONE_GENERATIONS, PHONE_NETWORKS, SENSOR_GROUPS, protocol, sensorFields,
} from "../contract.ts";
import type { SensorGroup } from "../contract.ts";

interface Range {
  min: number;
  max?: number;
}

const withRange = <T extends z.ZodNumber>(schema: T, { min, max }: Range) => {
  const atLeast = schema.min(min);
  return (max === undefined ? atLeast : atLeast.max(max)).optional();
};
/** A finite number inside the contract's range. */
const number = (range: Range) => withRange(z.number(), range);
const integer = (range: Range) => withRange(z.int(), range);

const timeMs = z.int().min(0);

const { location, heading, steps, battery, signal } = sensorFields;

const locationSchema = z
  .object({
    lat: number(location.lat),
    lon: number(location.lon),
    accuracyM: number(location.accuracyM),
    altitudeM: number(location.altitudeM),
    speedMps: number(location.speedMps),
    courseDeg: number(location.courseDeg),
    fixMs: integer(location.fixMs),
  })
  .refine((fix) => (fix.lat === undefined) === (fix.lon === undefined), "lat and lon come together");

const headingSchema = z.object({
  magneticDeg: number(heading.magneticDeg),
  trueDeg: number(heading.trueDeg),
  accuracy: z.enum(COMPASS_ACCURACIES).optional(),
});

const stepsSchema = z.object({
  today: integer(steps.today),
  sinceMs: integer(steps.sinceMs),
});

const batterySchema = z.object({
  percent: integer(battery.percent),
  charging: z.boolean().optional(),
});

/** Without a mobile network the generation is not looked at, whatever it holds. */
const withoutIdleGeneration = (group: unknown): unknown => {
  if (typeof group !== "object" || group === null || Array.isArray(group)) return group;
  const { generation, ...rest } = group as Record<string, unknown>;
  return rest.network === "cell" ? group : rest;
};

const signalSchema = z.preprocess(
  withoutIdleGeneration,
  z.object({
    network: z.enum(PHONE_NETWORKS).optional(),
    generation: z.enum(PHONE_GENERATIONS).optional(),
    bars: integer(signal.bars),
  }),
);

const isSensorGroup = (name: string): name is SensorGroup => (SENSOR_GROUPS as readonly string[]).includes(name);

/** Headset to phone: the groups wanted, replacing the last list. Unknown and repeated names are dropped. */
export const sensorsSubSchema = z.object({
  type: z.literal("sensors.sub"),
  groups: z.array(z.string()).transform((names) => [...new Set(names)].filter(isSensorGroup)),
  /** Absent means "live". */
  locationRate: z.enum(LOCATION_RATES).optional(),
});

/** Phone to headset. A group present replaces the one held; an absent one changes nothing. */
export const sensorsDataSchema = z.object({
  type: z.literal("sensors.data"),
  v: z.literal(protocol.sensorDataVersion),
  /** The phone's clock. */
  atMs: timeMs,
  location: locationSchema.optional(),
  heading: headingSchema.optional(),
  steps: stepsSchema.optional(),
  battery: batterySchema.optional(),
  signal: signalSchema.optional(),
});

/** Phone to headset: the wearer pressed Align. */
export const sensorsAlignSchema = z.object({
  type: z.literal("sensors.align"),
  atMs: timeMs,
});

export type SensorsSubMessage = z.infer<typeof sensorsSubSchema>;
export type SensorsDataMessage = z.infer<typeof sensorsDataSchema>;
export type SensorsAlignMessage = z.infer<typeof sensorsAlignSchema>;
