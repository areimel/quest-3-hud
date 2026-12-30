// AI provider keys. `reveal` is on the concrete stores only, for the AI module; operations see
// the write-only `SecretStore`.
import { eq } from "drizzle-orm";
import type { SecretStore } from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";
import type { Database } from "./db.ts";
import { secrets } from "./schema.ts";

/** Provided by the host; Electron's `safeStorage` in the desktop app. */
export interface SecretCipher {
  encrypt(plain: string): Uint8Array;
  decrypt(data: Uint8Array): string;
}

/** Keys encrypted with the host's cipher, in the database. */
export class DatabaseSecretStore implements SecretStore {
  readonly #database: Database;
  readonly #cipher: SecretCipher;

  constructor(database: Database, cipher: SecretCipher) {
    this.#database = database;
    this.#cipher = cipher;
  }

  async set(name: string, value: string): Promise<void> {
    let data: Buffer;
    try {
      data = Buffer.from(this.#cipher.encrypt(value));
    } catch {
      throw new OpError("unavailable", "The key could not be encrypted, so it was not saved.");
    }
    await this.#database.run(async () => {
      await this.#database.orm
        .insert(secrets)
        .values({ name, value: data })
        .onConflictDoUpdate({ target: secrets.name, set: { value: data } });
    });
  }

  async has(name: string): Promise<boolean> {
    return (await this.#read(name)) !== null;
  }

  async delete(name: string): Promise<void> {
    await this.#database.run(async () => {
      await this.#database.orm.delete(secrets).where(eq(secrets.name, name));
    });
  }

  async reveal(name: string): Promise<string | null> {
    const data = await this.#read(name);
    if (!data) return null;
    try {
      return this.#cipher.decrypt(data);
    } catch {
      throw new OpError("unavailable", "The saved key could not be read. Enter it again.");
    }
  }

  #read(name: string): Promise<Buffer | null> {
    return this.#database.run(async () => {
      const rows = await this.#database.orm.select().from(secrets).where(eq(secrets.name, name));
      return rows[0]?.value ?? null;
    });
  }
}

/** `anthropic` is read from `ANTHROPIC_API_KEY`, `openai-compatible` from `OPENAI_COMPATIBLE_API_KEY`. */
export function secretVariable(name: string): string {
  return `${name.toUpperCase().replace(/[^A-Z0-9]/g, "_")}_API_KEY`;
}

/** For a host that cannot encrypt: keys come from the environment and are never stored. */
export class EnvironmentSecretStore implements SecretStore {
  readonly readOnly = true;
  readonly #env: Readonly<Record<string, string | undefined>>;

  constructor(env: Readonly<Record<string, string | undefined>>) {
    this.#env = env;
  }

  async set(name: string, _value: string): Promise<void> {
    throw this.#readOnly(name);
  }

  async delete(name: string): Promise<void> {
    throw this.#readOnly(name);
  }

  async has(name: string): Promise<boolean> {
    return (await this.reveal(name)) !== null;
  }

  async reveal(name: string): Promise<string | null> {
    return this.#env[secretVariable(name)] || null;
  }

  #readOnly(name: string): OpError {
    return new OpError(
      "unavailable",
      `Keys cannot be saved here because this host has no way to encrypt them. Set the ${secretVariable(name)} environment variable, or use the desktop app.`,
    );
  }
}
