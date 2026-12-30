// Generates the app icons and the tray icon: the visor mark (a curved visor with a reticle) on the halo ground.
// Usage: node scripts/make-icons.mjs   (needs ImageMagick's `convert` on PATH)
import { execFileSync } from "node:child_process";
import { mkdirSync, writeFileSync, copyFileSync, mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";

// The Aegis hues (renderer/styles/theme.css).
const GROUND = "#0E1A1E";
const LINE = "#8FD6D0";
const LIVE = "#F2B65A";
const SIZES = [16, 24, 32, 48, 64, 128, 256, 512];

// 512 x 512 master. `detail` thins the lines for the large sizes.
function svg(detail) {
  const stroke = detail ? 22 : 40;
  return `<svg xmlns="http://www.w3.org/2000/svg" width="512" height="512" viewBox="0 0 512 512">
<rect width="512" height="512" rx="72" fill="${GROUND}"/>
<path d="M64 176C184 112 328 112 448 176V320C328 384 184 384 64 320Z" fill="none" stroke="${LINE}" stroke-width="${stroke}" stroke-linejoin="round"/>
<circle cx="256" cy="248" r="${detail ? 30 : 44}" fill="${LIVE}"/>
</svg>`;
}

function render(markup, size, out) {
  const dir = mkdtempSync(join(tmpdir(), "icons-"));
  const file = join(dir, "icon.svg");
  writeFileSync(file, markup);
  try {
    execFileSync("convert", ["-background", "none", "-density", String(Math.ceil((72 * size) / 512 * 4)), file,
      "-resize", `${size}x${size}`, `PNG32:${out}`]);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

mkdirSync("build/icons", { recursive: true });
for (const size of SIZES) render(svg(size >= 64), size, `build/icons/${size}x${size}.png`);
copyFileSync("build/icons/512x512.png", "build/icon.png");
render(svg(false), 32, "build/tray.png");
console.log("wrote build/icons/*, build/icon.png, build/tray.png");
