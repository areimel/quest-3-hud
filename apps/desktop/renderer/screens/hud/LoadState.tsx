import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";

/** A card's content before its data: a skeleton, or the failure with a retry. */
export function LoadState({ loading, message, retry }: { loading: boolean; message?: string; retry(): void }) {
  if (loading) return <Skeleton className="h-32 w-full" />;
  return (
    <div role="alert" className="flex flex-wrap items-center justify-between gap-3">
      <p className="text-destructive">{message ?? "This could not be read."}</p>
      <Button variant="outline" size="sm" onClick={retry}>Try again</Button>
    </div>
  );
}
