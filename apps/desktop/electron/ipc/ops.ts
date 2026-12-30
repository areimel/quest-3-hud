import { service } from "../service/companion";
import { runOpCall } from "../service/opCall";
import { emit, handle } from "./handle";
import { v } from "./validate";

export function register(): void {
  // Name, input and id are checked in runOpCall, which answers with a typed error instead of throwing.
  handle("ops:invoke", v.args(v.raw, v.raw, v.raw), (name, input, callId) =>
    runOpCall(service, [name, input, callId], (id, event) => emit("ops:event", { callId: id, event })) );
  handle("ops:describe", v.none, () => service.operations().catch(() => []));
  handle("ops:status", v.none, () => service.status());
  handle("ops:retry", v.none, () => service.retry());
}
