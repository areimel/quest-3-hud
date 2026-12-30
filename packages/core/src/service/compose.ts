// Builds the one real OpContext a host runs with: store, link server, sync and AI wired together.
// Every program that can host (the desktop app, `hud service`) passes the result to connectOrHost.
import type { SecretCipher } from "../store/secrets.ts";
import type { CreateContext } from "./host.ts";

export interface CompanionOptions {
  /** Encrypts AI provider keys at rest. Null on a headless host, which reads keys from the environment. */
  cipher: SecretCipher | null;
  /** Shown to the headset when pairing if the pcName setting is empty. */
  hostName?: string;
}

export function createCompanionContext(_options: CompanionOptions): CreateContext {
  return () => {
    throw new Error("createCompanionContext is not wired yet");
  };
}
