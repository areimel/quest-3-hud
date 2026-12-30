// A headless host with the real context, as `hud service` runs it; started by compose.test.ts.
import { allOps, createRegistry } from "../../src/ops/registry.ts";
import { createCompanionContext } from "../../src/service/compose.ts";
import { connectOrHost } from "../../src/service/connect.ts";

void connectOrHost({
  createContext: createCompanionContext({
    cipher: null,
    env: {},
    link: { listenHost: "127.0.0.1", port: 0 },
  }),
  registry: createRegistry(allOps),
}).then(async (client) => {
  if (client.role === "client") await client.close();
});
