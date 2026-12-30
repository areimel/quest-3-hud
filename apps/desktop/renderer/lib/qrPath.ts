/** Light modules around the code, as the QR standard asks, so a camera can find its edge. */
export const QUIET_ZONE = 4;

/** An SVG path of the dark modules, one unit each, a run per rectangle. */
export function qrPath(size: number, isDark: (row: number, column: number) => boolean): string {
  let path = "";
  for (let row = 0; row < size; row++) {
    for (let column = 0; column < size; column++) {
      if (!isDark(row, column)) continue;
      let end = column + 1;
      while (end < size && isDark(row, end)) end++;
      path += `M${column + QUIET_ZONE} ${row + QUIET_ZONE}h${end - column}v1h${column - end}z`;
      column = end;
    }
  }
  return path;
}
