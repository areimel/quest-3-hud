import { ImageOff } from "lucide-react";
import { useEffect, useState } from "react";
import { cn } from "@/lib/utils";
import { scanPictureUrl } from "../../../shared/scanPicture";
import { retryDelay } from "./pictureRetry";

interface Props {
  id: string;
  hasPicture: boolean;
  version: string | number;
  alt: string;
  className?: string;
}

/** The scan's picture, or a neutral placeholder while there is none. */
export function ScanPicture({ id, hasPicture, version, alt, className }: Props) {
  const [attempt, setAttempt] = useState(0);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    if (!failed) return;
    const again = (next: number) => { setAttempt(next); setFailed(false); };
    const delay = retryDelay(attempt);
    const timer = delay === null ? undefined : setTimeout(() => again(attempt + 1), delay);
    const off = window.app.on("ops:changed", () => again(0));
    return () => { clearTimeout(timer); off(); };
  }, [failed, attempt]);

  if (!hasPicture || failed) {
    return (
      <div role="img" aria-label={`${alt}: no picture yet`} className={cn("flex items-center justify-center bg-muted text-muted-foreground", className)}>
        <ImageOff aria-hidden="true" className="size-6" strokeWidth={1.25} />
      </div>
    );
  }
  return (
    <img
      src={scanPictureUrl(id, attempt ? `${version}-${attempt}` : version)}
      alt={alt}
      loading="lazy"
      decoding="async"
      onError={() => setFailed(true)}
      className={cn("bg-muted", className)}
    />
  );
}
