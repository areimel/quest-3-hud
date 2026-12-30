import { Glasses } from "lucide-react";
import { EmptyState } from "../../components/EmptyState";
import { Screen } from "../../components/Screen";

export default function HeadsetScreen() {
  return (
    <Screen title="Headset" description="Pair your Quest 3 and watch the link.">
      <EmptyState icon={Glasses} message="No headset paired yet." />
    </Screen>
  );
}
