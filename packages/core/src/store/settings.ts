// PC settings, as JSON values by key. Secrets are in secrets.ts.
import { eq } from "drizzle-orm";
import type { SettingsStore } from "../ops/context.ts";
import type { Database } from "./db.ts";
import { settings } from "./schema.ts";

export function createSettingsStore(database: Database): SettingsStore {
  const { orm } = database;
  return {
    get: <T>(key: string) =>
      database.run(async () => {
        const rows = await orm.select().from(settings).where(eq(settings.key, key));
        return rows[0] ? (JSON.parse(rows[0].value) as T) : undefined;
      }),
    set: (key, value) =>
      database.run(async () => {
        const json: string | undefined = JSON.stringify(value);
        if (json === undefined) {
          await orm.delete(settings).where(eq(settings.key, key));
          return;
        }
        await orm
          .insert(settings)
          .values({ key, value: json })
          .onConflictDoUpdate({ target: settings.key, set: { value: json } });
      }),
  };
}
