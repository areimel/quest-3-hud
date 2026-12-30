// A headless host as `hud service` would run it; started by connect.test.ts.
import { connectOrHost } from "../../src/service/connect.ts";
import { createContext, registry } from "./fixtures.ts";

void connectOrHost({ createContext, registry }).then(async (client) => {
  // Lost the race to another host.
  if (client.role === "client") await client.close();
});
