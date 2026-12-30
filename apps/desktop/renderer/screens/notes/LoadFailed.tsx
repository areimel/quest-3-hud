import { TriangleAlert } from "lucide-react";
import { Button } from "@/components/ui/button";
import { EmptyState } from "../../components/EmptyState";

export function LoadFailed({ message, retry }: { message: string; retry(): void }) {
  return (
    <EmptyState icon={TriangleAlert} message={message}>
      <Button variant="outline" onClick={retry}>Try again</Button>
    </EmptyState>
  );
}
