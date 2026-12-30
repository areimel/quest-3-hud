import { Timer } from "lucide-react";
import { EmptyState } from "../../components/EmptyState";
import { Screen } from "../../components/Screen";

export default function TimerScreen() {
  return (
    <Screen title="Timer" description="The countdown the HUD shows.">
      <EmptyState icon={Timer} message="No timer is running." />
    </Screen>
  );
}
