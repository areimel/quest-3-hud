import { TriangleAlert, type LucideIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import { cn } from "@/lib/utils";
import { EmptyState } from "./EmptyState";

interface Props {
  message: string;
  /** Left out when trying again cannot help. */
  retry?(): void;
  /** `screen` fills the space the content would; `inline` is one line within it. */
  variant?: "screen" | "inline";
  /** For the `screen` variant. */
  icon?: LucideIcon;
  /** For the `inline` variant: how it sits where it is used. */
  className?: string;
}

/** Something could not be read: why, and a way to try again. */
export function LoadFailed({ message, retry, variant = "screen", icon = TriangleAlert, className }: Props) {
  const button = retry && (
    <Button variant="outline" size={variant === "inline" ? "sm" : "default"} onClick={retry}>Try again</Button>
  );
  if (variant === "screen") {
    return <EmptyState icon={icon} message={message}>{button}</EmptyState>;
  }
  return (
    <div role="alert" className={cn("flex flex-wrap items-center gap-2", className)}>
      <p className="text-destructive">{message}</p>
      {button}
    </div>
  );
}
