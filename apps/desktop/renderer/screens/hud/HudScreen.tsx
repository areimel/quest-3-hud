import { SlidersHorizontal } from "lucide-react";
import { EmptyState } from "../../components/EmptyState";
import { Screen } from "../../components/Screen";

export default function HudScreen() {
  return (
    <Screen title="HUD settings" description="Weather and preferences on the headset.">
      <EmptyState icon={SlidersHorizontal} message="Headset preferences appear here once a headset is paired." />
    </Screen>
  );
}
