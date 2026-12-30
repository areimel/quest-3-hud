import { ScanSearch } from "lucide-react";
import { EmptyState } from "../../components/EmptyState";
import { Screen } from "../../components/Screen";

export default function CatalogScreen() {
  return (
    <Screen title="Catalog" description="Objects saved by Scan mode.">
      <EmptyState icon={ScanSearch} message="Nothing scanned yet." />
    </Screen>
  );
}
