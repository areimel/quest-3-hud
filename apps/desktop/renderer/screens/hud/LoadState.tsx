import { Skeleton } from "@/components/ui/skeleton";
import { LoadFailed } from "../../components/LoadFailed";

/** A card's content before its data: a skeleton, or the failure with a retry. */
export function LoadState({ loading, message, retry }: { loading: boolean; message?: string; retry(): void }) {
  if (loading) return <Skeleton className="h-32 w-full" />;
  return <LoadFailed variant="inline" className="justify-between gap-3" message={message ?? "This could not be read."} retry={retry} />;
}
