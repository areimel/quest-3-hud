// Provider keys, stored under the provider's id. A key goes to the provider's client and nowhere
// else: never into a log, a result, an error or a prompt.

/** The one thing needed from the key store; a headless host passes none. */
export interface KeySource {
  reveal(name: string): Promise<string | null>;
}

export type Environment = Readonly<Record<string, string | undefined>>;

export function environmentKey(variable: string | null, env: Environment = process.env) {
  return (variable && env[variable]?.trim()) || null;
}

/** The stored key, else the environment variable. A key store that fails counts as empty. */
export async function providerKey(
  source: KeySource | null,
  provider: string,
  variable: string | null,
  env?: Environment,
): Promise<string | null> {
  const stored = await source?.reveal(provider).catch(() => null);
  return stored || environmentKey(variable, env);
}
