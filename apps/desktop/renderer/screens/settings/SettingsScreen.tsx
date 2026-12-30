import { Screen } from "../../components/Screen";
import { AboutSection } from "./AboutSection";
import { AppearanceSection } from "./AppearanceSection";
import { DataSection } from "./DataSection";

export default function SettingsScreen() {
  return (
    <Screen title="App settings" description="How this computer runs the companion.">
      <div className="flex max-w-2xl flex-col gap-4">
        <AppearanceSection />
        <DataSection />
        <AboutSection />
      </div>
    </Screen>
  );
}
