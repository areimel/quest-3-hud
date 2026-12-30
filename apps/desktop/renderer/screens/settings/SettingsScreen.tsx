import { Screen } from "../../components/Screen";
import { AboutSection } from "./AboutSection";
import { AiSection } from "./AiSection";
import { AppearanceSection } from "./AppearanceSection";
import { CliSection } from "./CliSection";
import { DataSection } from "./DataSection";
import { ServiceSection } from "./ServiceSection";
import { ThisPcSection } from "./ThisPcSection";

export default function SettingsScreen() {
  return (
    <Screen title="App settings" description="How this computer runs the companion.">
      <div className="flex max-w-2xl flex-col gap-4">
        <AppearanceSection />
        <AiSection />
        <ThisPcSection />
        <CliSection />
        <ServiceSection />
        <DataSection />
        <AboutSection />
      </div>
    </Screen>
  );
}
