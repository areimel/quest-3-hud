# CLAUDE.md (apps/android)

Kotlin. `link/` is plain JVM (no Android imports); `app/` is Compose. See `README.md`.

## Commands (from the repo root)

| Command | Purpose |
| --- | --- |
| `apps/android/gradlew -p apps/android :link:test` | Protocol, store, sync and server tests |
| `apps/android/gradlew -p apps/android :app:testDebugUnitTest` | App unit tests |
| `apps/android/gradlew -p apps/android assembleDebug` | Build the APK |
| `apps/android/gradlew -p apps/android :link:installDist` | Build the test server |

## Rules

- **One Gradle build at a time** on this machine. Agents run it through a shared lock.
- **Contract first.** Wire names, limits and enum values come from `packages/schema/hud-contract.json` and `vectors/`; `ContractTest` checks `Contract.kt` against them. The wire itself is `docs/companion/protocol.md`: change the document, TypeScript, C# and Kotlin together.
- **`link/`:** use no `java.*` API newer than Android 10. JSON is the `JsonElement` tree, read with `contract/JsonRead.kt`; no `@Serializable`.
- **Never log** a secret, code, proof, message body or location. `LinkLog` takes ids, codes and counts only. No `toString()` of a body or reading in an exception.
- No Google Play Services. Versions are in `gradle/libs.versions.toml`; compile SDK stays 36.
- Files stay under about 300 to 400 lines. Tests find repo files with `RepoFiles`, never an absolute path.
