import { create } from "qrcode";
import { useMemo } from "react";
import { QUIET_ZONE, qrPath } from "../lib/qrPath";

interface Props {
  /** May be a secret (the pairing address): never log it. */
  text: string;
  /** Wanted width in CSS pixels; rounded down to whole modules so edges stay sharp. */
  size?: number;
}

/** Black on white in both themes, with its quiet zone, for the headset camera to read off the monitor. */
export function QrCode({ text, size = 480 }: Props) {
  const { units, path } = useMemo(() => {
    const { modules } = create(text, { errorCorrectionLevel: "M" });
    return {
      units: modules.size + QUIET_ZONE * 2,
      path: qrPath(modules.size, (row, column) => Boolean(modules.get(row, column))),
    };
  }, [text]);
  const width = Math.max(1, Math.floor(size / units)) * units;
  return (
    <svg role="img" aria-label="Pairing QR code" width={width} height={width} viewBox={`0 0 ${units} ${units}`}
      shapeRendering="crispEdges" className="shrink-0">
      {/* Fixed colours, not theme tokens: a scanner needs the contrast. */}
      <rect width={units} height={units} fill="white" />
      <path d={path} fill="black" />
    </svg>
  );
}
