// A host over an in-memory context, for the end-to-end test. Separate from the real compose.
import { allOps, createRegistry } from "@quest3hud/core/ops/registry";
import { createTestContext } from "@quest3hud/core/ops/testing";
import { connectOrHost } from "@quest3hud/core/service/connect";

void connectOrHost({
  createContext: () => ({ context: createTestContext(), dispose: () => {} }),
  registry: createRegistry(allOps),
}).then(() => process.stdout.write("ready\n"));
