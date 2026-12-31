// The cross-language test against the Kotlin phone server. It needs a JVM, so it has its own run.
import { defineConfig } from "vitest/config";

export default defineConfig({
  test: {
    include: ["tests/phone/**/*.e2e.ts"],
    fileParallelism: false,
    testTimeout: 30_000,
    // A first Gradle build is slow.
    hookTimeout: 300_000,
  },
});
