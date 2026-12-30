import { Glasses } from "lucide-react";
import { EmptyState } from "../../components/EmptyState";
import { Screen } from "../../components/Screen";
import { useLinkStatus, type LinkStatus } from "../../hooks/useLinkStatus";

function message(link: LinkStatus): string {
  switch (link.state) {
    case "unknown": return "The headset's status is not known yet.";
    case "unpaired": return "No headset paired yet.";
    case "offline": return `${link.deviceName} is paired and offline.`;
    case "connected": return `${link.deviceName} is connected.`;
  }
}

export default function HeadsetScreen() {
  const link = useLinkStatus();
  return (
    <Screen title="Headset" description="Pair your Quest 3 and watch the link.">
      <EmptyState icon={Glasses} message={message(link)} />
    </Screen>
  );
}
