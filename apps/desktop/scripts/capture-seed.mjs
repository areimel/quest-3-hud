// Seeds a profile directory for a manual run: node scripts/capture-seed.mjs <dir> [--light]
import { resolve } from "node:path";
import { seedProfile } from "./lib/seed.mjs";

const args = process.argv.slice(2);
const dirArg = args.find((a) => !a.startsWith("--"));
if (!dirArg) {
  console.error("usage: node scripts/capture-seed.mjs <dir> [--light]");
  process.exit(2);
}
const dir = resolve(dirArg);
seedProfile(dir, { light: args.includes("--light") });
console.log(`profile: ${dir}`);
