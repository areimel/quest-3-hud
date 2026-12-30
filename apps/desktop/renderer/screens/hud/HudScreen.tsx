import { SettingsCard } from "../../components/SettingsCard";
import { Screen } from "../../components/Screen";
import { PreferencesCard } from "./PreferencesCard";
import { WeatherCard } from "./WeatherCard";

export default function HudScreen() {
  return (
    <Screen title="HUD settings" description="Preferences and weather shared by every profile on the headset.">
      <div className="flex w-full max-w-2xl flex-col gap-4">
        <PreferencesCard />
        <WeatherCard />
        <SettingsCard title="Stays on the headset">
          <p className="text-muted-foreground">
            North calibration, the downloaded forecast and the Scan server settings are not synced.
            Pairing sets the Scan server settings.
          </p>
        </SettingsCard>
      </div>
    </Screen>
  );
}
