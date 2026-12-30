// `weather` (protocol 5.6): the place and unit, not the cached forecast.
import { z } from "zod";
import { defaults, limits, temperatureUnitSchema } from "../contract.ts";
import type { TemperatureUnit } from "../contract.ts";
import { flat } from "../text.ts";
import { clamp, lineSchema } from "./shared.ts";

export const weatherSchema = z.object({
  placeName: lineSchema(limits.placeNameMaxLength),
  latitude: z.number().min(-90).max(90),
  longitude: z.number().min(-180).max(180),
  hasLocation: z.boolean(),
  unit: temperatureUnitSchema,
});

export type Weather = z.output<typeof weatherSchema>;

export function defaultWeather(): Weather {
  return { ...defaults.weather, unit: defaults.weather.unit as TemperatureUnit };
}

export function cleanWeather(weather: Weather): Weather {
  const { hasLocation, unit } = weather;
  const coordinate = (value: number, limit: number) =>
    hasLocation && Number.isFinite(value) ? clamp(value, -limit, limit) : 0;
  return {
    placeName: hasLocation ? flat(weather.placeName, limits.placeNameMaxLength) : "",
    latitude: coordinate(weather.latitude, 90),
    longitude: coordinate(weather.longitude, 180),
    hasLocation,
    unit,
  };
}
