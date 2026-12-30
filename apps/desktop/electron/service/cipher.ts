import { safeStorage } from "electron";
import type { SecretCipher } from "@quest3hud/core/store/secrets";

/** AI keys encrypted by the desktop's keyring, or null when it has none. Call after app ready. */
export function safeStorageCipher(): SecretCipher | null {
  if (!safeStorage.isEncryptionAvailable()) return null;
  return {
    encrypt: (plain) => safeStorage.encryptString(plain),
    decrypt: (data) => safeStorage.decryptString(Buffer.from(data)),
  };
}
