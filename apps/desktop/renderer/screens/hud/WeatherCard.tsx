import { Button } from "@/components/ui/button";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { TEMPERATURE_UNITS, type TemperatureUnit } from "@quest3hud/schema/contract";
import { useMutation, useOp } from "../../data/ops";
import { SettingsCard, SettingsRow } from "../../components/SettingsCard";
import { LoadState } from "./LoadState";
import { PlaceSearch } from "./PlaceSearch";
import { formatCoordinates } from "./searchModel";

export function WeatherCard() {
  const { data: weather, error, loading, refresh } = useOp("weather.get");
  const clear = useMutation("weather.clearPlace");
  const setUnit = useMutation("weather.setUnit");
  return (
    <SettingsCard title="Weather">
      {!weather ? (
        <LoadState loading={loading} message={error?.message} retry={refresh} />
      ) : (
        <>
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="min-w-0">
              <p className="font-medium break-words">{weather.hasLocation ? weather.placeName : "No place set"}</p>
              <p className="text-xs text-muted-foreground">
                {weather.hasLocation
                  ? formatCoordinates(weather.latitude, weather.longitude)
                  : "Search below to show the weather on the headset."}
              </p>
            </div>
            {weather.hasLocation && (
              <Button variant="outline" size="sm" disabled={clear.pending} onClick={() => void clear.run()}>
                Clear place
              </Button>
            )}
          </div>
          <SettingsRow label="Temperature unit" hint="Used by the weather widget.">
            <ToggleGroup
              type="single"
              variant="outline"
              aria-label="Temperature unit"
              value={weather.unit}
              onValueChange={(unit) => unit && void setUnit.run({ unit: unit as TemperatureUnit })}
            >
              {TEMPERATURE_UNITS.map((unit) => (
                <ToggleGroupItem key={unit} value={unit} aria-label={unit}>°{unit[0]}</ToggleGroupItem>
              ))}
            </ToggleGroup>
          </SettingsRow>
          <PlaceSearch />
          <p className="text-xs text-muted-foreground">
            The search sends the place name from this computer to the Open-Meteo geocoding service.
            The headset fetches the forecast itself.
          </p>
        </>
      )}
    </SettingsCard>
  );
}
