import { LayoutDashboard } from "lucide-react";
import { EmptyState } from "../../components/EmptyState";
import { Screen } from "../../components/Screen";

export default function ProfilesScreen() {
  return (
    <Screen title="Profiles" description="Arrange widgets on the visor.">
      <EmptyState icon={LayoutDashboard} message="No profiles yet. Pair a headset to bring its profiles here." />
    </Screen>
  );
}
