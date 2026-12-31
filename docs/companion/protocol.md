# Companion link protocol, version 1

The contract between the headset app (`apps/vr`, C#), the PC (`packages/schema`, `packages/core`, TypeScript) and the Android app (`apps/android`, Kotlin). Each side can be built from this document alone.

- Numbers, limits, enum values, widgets and sections: `packages/schema/hud-contract.json`. If a number here differs from that file, the file wins.
- Test vectors: `packages/schema/vectors/handshake.json`, `revisions.json` and `sensors.json`. All three languages run them.
- **Must**, **must not** and **may** are used strictly. "Headset" and "PC" name the two sides; "PC" also covers a phone acting as server, with the differences in section 12.

Contents: [1 Conventions](#1-conventions) · [2 Transport and HTTP](#2-transport-and-http) · [3 Pairing](#3-pairing) · [4 Handshake](#4-handshake) · [5 Documents](#5-documents) · [6 Revisions](#6-revisions) · [7 Sync](#7-sync) · [8 Timer edits](#8-timer-edits) · [9 Message list](#9-message-list) · [10 Known weaknesses](#10-known-weaknesses) · [11 Clarifications](#11-clarifications) · [12 A phone as the second server](#12-a-phone-as-the-second-server)

## 1. Conventions

### JSON

- UTF-8 without a byte order mark. Property names are camelCase. Enum values are the exact PascalCase C# names; numbers and other casings are invalid.
- A property that would be null is left out. A receiver treats null as absent.
- Every field shown is required unless marked *optional*. Unknown properties must be ignored, never rejected.
- **Times are integer Unix milliseconds.** ISO date strings are never used.
- Integers must be within ±(2^53 − 1). `NaN` and infinity do not exist in JSON and must not be sent.
- The PC writes fractional settings (`follow.*`, `brightness`, `curveRadius`) with at most 3 decimals, because the headset stores 32-bit floats.
- Lengths of text are counted in UTF-16 code units (`string.Length` in both languages).
- Dictionary keys (`options`, `docs` in a manifest) are sent as they are, with no case change.

**C# gotcha.** `JObject.Parse` and `JToken` properties turn text that looks like an ISO date into a `DateTime`, which would change a note reading `2026-12-30T10:00:00Z`. Everything that reads a message or a document body into a `JToken` must use a reader with `DateParseHandling.None`.

### Binary values

`base64url` means RFC 4648 section 5 without `=` padding. A receiver must reject a value that does not decode to the stated number of bytes. `hex` is lowercase.

### Device ids

`hs_` (headset), `pc_` (PC) or `ph_` (phone) and 16 lowercase hex digits (8 random bytes), for example `hs_0011223344556677`. Made once per installation and kept. An id is not a secret.

### Link time

**Link time is the PC's clock.** The headset measures `offsetMs = PC time − headset time` (section 7.2), stores it, and uses:

- `linkNow = headset clock + offsetMs` for revisions and signed requests;
- `wire = local + offsetMs`, `local = wire − offsetMs` for `anchorUtcMs` and `alertDueUtcMs` of the timer, where 0 stays 0.

No other time is converted (`savedUtcMs` is display data). Before the first measurement `offsetMs` is 0. The PC never converts anything. For a headset that has a phone, see 12.3.

## 2. Transport and HTTP

The PC runs one HTTP/1.1 server, port **47800** by default (a PC setting), on all IPv4 interfaces. If the port is taken the PC reports an error; it must not move to another port by itself, because the headset remembers the port. It tries the same port again, waiting longer each time, for as long as the server should be running. When the user changes the port, the PC listens on the new one before it gives up the old one; if it cannot, nothing changes.

| Route | Purpose | Authentication |
| --- | --- | --- |
| `GET /v1/models` | Scan server connection test | Bearer describer key |
| `POST /v1/chat/completions` | Describe a scan | Bearer describer key |
| `GET /v1/scans/{id}/picture` | Headset downloads a scan picture | Signed (2.3) |
| `PUT /v1/scans/{id}/picture` | Headset uploads a scan picture | Signed (2.3) |
| `GET /link` | WebSocket for pairing and sync | Handshake (section 4) |

For every request the PC must:

- close the connection if the remote address is not local, by the rule of `LocalNetwork.IsLocalHost`: loopback, 10/8, 172.16/12, 192.168/16, 169.254/16, 100.64/10, and for IPv6 `::1`, fc00::/7, fe80::/10 and IPv4-mapped forms of the above; A phone also closes a connection that reached it on an address it does not offer (12.1), such as mobile data, and serves IPv4 only. It may do either before reading the request, with or without a 403;
- answer 403 if there is an `Origin` header (a web page is asking) or if the `Host` header is not an IP literal or `localhost` (DNS rebinding);
- send no CORS headers and no redirects;
- never log a key, signature, proof, code, picture or body.

A server may also close the connection after any refusal, limit the request head to 8 KiB and 10 s, and refuse a request for `/link` that has a body. The phone does all three.

Unknown routes answer 404; a wrong method answers 405.

**Error body** on every HTTP route. The describer code on the headset shows `message` to the wearer, cut at 100 characters, so it must be one short plain sentence.

```json
{ "error": { "message": "No AI provider is set up on the PC.", "type": "provider-missing" } }
```

### 2.1 `GET /v1/models`

Request header `Authorization: Bearer q3h_...` (section 4.4). The headset waits 10 s. Response 200:

```json
{ "object": "list", "data": [ { "id": "default", "object": "model", "created": 0, "owned_by": "quest3-hud" } ] }
```

The first entry must be `default`; the PC's configured vision model id may follow as a second entry. The headset accepts any 2xx whose body has a `data` array. With model `default` it shows "Connected."; with any other model the id must be in the list.

### 2.2 `POST /v1/chat/completions`

This is the existing protocol of `DescriberApi.cs`; the headset does not change it. Headers: `Content-Type: application/json` and the Bearer key. Example body (shown with line breaks; the headset sends it compact):

```json
{
  "model": "default",
  "messages": [
    { "role": "system", "content": "You identify the main object in a photo for a heads-up display. Reply only with JSON holding name, category, summary and details. Use plain, factual language. The summary is at most two sentences. Details are up to four short lines of practical facts, such as material, typical use, safety or care. If you are unsure, say so." },
    { "role": "user", "content": [
      { "type": "image_url", "image_url": { "url": "data:image/jpeg;base64,/9j/4AAQ..." } },
      { "type": "text", "text": "Identify the main object in this photo. The on-device detector guessed \"scissors\". Treat that as a hint which may be wrong." }
    ] }
  ],
  "response_format": { "type": "json_schema", "json_schema": { "name": "scan_description", "strict": true, "schema": {
    "type": "object",
    "properties": {
      "name": { "type": "string" }, "category": { "type": "string" }, "summary": { "type": "string" },
      "details": { "type": "array", "items": { "type": "string" } }
    },
    "required": ["name", "category", "summary", "details"],
    "additionalProperties": false
  } } },
  "max_tokens": 400,
  "temperature": 0.2,
  "stream": false
}
```

The sentence about the detector is absent when there is no label. The picture is a JPEG at quality 80, at most 512 pixels on its longer side.

What the PC does:

1. Accept a body up to `maxDescriberBodyBytes` (4 MiB), else 413. Bad JSON, `stream: true`, or no user message with exactly one `data:image/jpeg;base64,` picture: 400.
2. Ignore `model`; use the vision model chosen in the PC settings. `max_tokens`, `temperature` and `response_format` are hints: the PC always produces a `scan_description` object.
3. Clean the result to the `scanDescription` limits (5.7).
4. Answer within `describerDeadlineMs` (80 s; the headset gives up at 90 s) with at most 256 KiB.

Response 200. `content` is **a string holding JSON**, not an object. There must be no top-level `error` or `detail` property: the headset treats either as a failure even with status 200.

```json
{
  "id": "chatcmpl-3f2a9c0e",
  "object": "chat.completion",
  "created": 1798675200,
  "model": "default",
  "choices": [ {
    "index": 0,
    "message": { "role": "assistant", "content": "{\"name\":\"Scissors\",\"category\":\"Hand tool\",\"summary\":\"General-purpose scissors with plastic handles.\",\"details\":[\"Stainless steel blades\",\"Keep away from children\"]}" },
    "finish_reason": "stop"
  } ]
}
```

`created` here is in seconds, as OpenAI defines it. It is the one exception to the millisecond rule, and the headset does not read it. At least one of the four description fields must be non-blank. When the model cannot tell, use `"name": "Unknown object"` and say so in `summary`.

| Status | When | What the wearer sees |
| --- | --- | --- |
| 400 | Bad body | `error.message` |
| 401 | Missing or unknown key | "The server refused the API key." (body not read) |
| 413 | Body too large | `error.message` |
| 502 | The AI provider failed or refused | `error.message` |
| 503 | No provider or key set up on the PC | `error.message` |
| 504 | No answer within 80 s | `error.message` |

The PC must not answer 403 for a provider problem: the headset would blame the key.

### 2.3 Scan pictures

`{id}` is the scan id, `^[A-Za-z0-9_-]{1,64}$`. The headset is always the client. Bodies are JPEG, start with bytes `FF D8 FF`, and are at most `maxPictureBytes` (2 MiB). A picture never changes once its scan exists.

Every request carries:

| Header | Value |
| --- | --- |
| `X-Q3Hud-Device` | The headset's device id |
| `X-Q3Hud-Time` | `linkNow`, decimal |
| `X-Q3Hud-Nonce` | 16 fresh random bytes, base64url |
| `X-Q3Hud-Signature` | Below, base64url |
| `Content-Type` | `image/jpeg` (PUT only) |

`LP(x)` is defined in 4.2. `path` is the path exactly as in the request line (`/v1/scans/3f2a.../picture`); there is no query string.

```
message   = LP("q3hud-http/1") || LP(method) || LP(path) || LP(deviceId) || LP(time as decimal)
            || LP(nonce, 16 raw bytes) || LP(SHA-256(body), 32 raw bytes)
signature = HMAC-SHA256(httpKey, message)
```

`method` is uppercase. For GET the body is zero bytes long, and its SHA-256 is still included. `httpKey` comes from 4.4 and is never sent.

The PC checks in this order: device known; time within ±120 s of its clock; nonce not used by this device in the last 5 minutes; signature equal in constant time. Any failure is 401 with `type` `bad-signature`, except the clock check, which uses `clock-skew`. A nonce is remembered only after its signature was accepted.

| Request | Success | Other answers |
| --- | --- | --- |
| GET | 200, `Content-Type: image/jpeg`, `Content-Length` | 404 no live scan document, or no picture |
| PUT | 204, also when the PC already has this same picture | 404 no such scan document; 409 SHA-256 differs from `picture.sha256` in the document; 413; 415 not a JPEG |

The headset checks a downloaded picture against `picture.sha256` and discards it if it differs.

## 3. Pairing

A headset is paired with one PC and, separately, one phone (12.1), and in the MVP a PC with one headset. Completing a pairing replaces the earlier one on each side: the PC deletes the old device record (after sending `unpair` if that headset is connected), the headset overwrites its pairing file. Synced documents stay on both sides.

### 3.1 The offer

Starting pairing on the PC creates one **offer**, replacing any earlier one:

| Part | Value |
| --- | --- |
| `pairingSecret` | 16 random bytes, for the QR code |
| `code` | 8 random characters from `0123456789ABCDEFGHJKMNPQRSTVWXYZ`, shown as `7K3M-9QXT` |
| `codeSalt` | 16 random bytes |
| Lifetime | 5 minutes |

The secret and the code are independent. The first successful pairing by either way ends the offer, as do cancelling and expiry. Three wrong `auth` messages in mode `pair-code` lock the code for the rest of the offer; the QR way stays open. A connection that never sends `auth` does not count as an attempt. The PC computes the code's key (4.3) once, when the offer is made.

A server that was started only for pairing stops when the offer is cancelled or expires unused, unless a headset is paired or the PC is set to start the server at launch.

### 3.2 QR payload

```
q3hud://pair?v=1&a=192.168.1.20,10.0.0.5&p=47800&i=pc_ffeeddccbbaa9988&n=Workshop%20PC&s=AAECAwQFBgcICQoLDA0ODw
```

| Param | Meaning |
| --- | --- |
| `v` | Payload version: `1` |
| `a` | One or two local IPv4 addresses of the PC, best first, separated by a plain comma |
| `p` | Port, 1 to 65535 |
| `i` | The server's device id |
| `k` | *Optional.* `phone` for a phone (12.1) |
| `n` | *Optional.* PC name, percent-encoded UTF-8 |
| `s` | `pairingSecret`, base64url, 22 characters |

**Builder.** Order as shown. The whole must be at most **130 characters**: shorten `n` by whole characters until it fits (and leave it out if empty). With two addresses of full length, 22 encoded characters remain for the name. Choose addresses from interfaces that are up and not internal, skipping container and virtual-machine bridges (`docker*`, `br-*`, `veth*`, `virbr*`), with 192.168/16 first, then 10/8, then 172.16/12, then the rest. For a phone, see 12.1.

**Drawing.** Byte mode, error correction M, black on white in every app theme, with a quiet zone of 4 modules. 130 characters give at most QR version 8. The desktop must draw the code **at least 12 cm wide on screen** (10 cm is the lowest that may work) and offer a full-window view; the headset's camera image is 1280×960. For a phone, see 12.1.

**Parser.** Parameters may come in any order. Unknown ones are ignored; a repeated one is invalid. `+` is a plus sign, not a space. Every address must pass `LocalNetwork.IsLocalHost` and be an IP literal. Results: `not-pairing` (another scheme or host; keep scanning silently), `version-unsupported` (`v` is not 1), `invalid`. Cases are in `handshake.json`.

The headset tries each address in turn, 3 s each, then runs mode `pair-qr`. The `pcId` in `challenge` must equal `i`.

### 3.3 Typed code

The wearer types the PC's address (`192.168.1.20` or `192.168.1.20:47800`; the default port if left out) and the code. The address must be a local IP. The headset normalises the code: uppercase; remove spaces and hyphens; `O` becomes `0`, `I` and `L` become `1`. Anything but 8 characters of the alphabet is refused without connecting. Then it runs mode `pair-code`; the PC id is learned from `challenge`.

**This way is weaker than the QR code**, see section 10.

### 3.4 After success

The headset, once it has checked the PC's proof in `welcome`:

1. Saves the pairing in its private no-backup folder: `pcId`, `pcName`, addresses, port and `deviceSecret`. If saving fails it closes the link and reports the failure.
2. Points the scan server at the PC, in this order: `Scan.ServerUrl = "http://<address in use>:<port>"`, then `Scan.Model = "default"`, then `DescriberService.SetApiKey(describerKey)`, then `Scan.ServerEnabled = true`. This replaces a server typed earlier. On a reconnect through another address it repeats this, but only if the scan server was still the PC.
3. Continues with section 7.

The PC saves the device record (`deviceId`, name, `deviceSecret`) **before** it sends `welcome`. If `welcome` is lost, the wearer pairs again with a new offer and the record is replaced.

### 3.5 Forgetting

- **From the headset:** send `unpair` if connected; delete the pairing file; if the scan server is still the PC, clear the key and switch the server off. Keep all documents and revisions.
- **From the PC:** send `unpair` if connected; delete the device record, which also ends its Bearer and signing keys. Keep all documents.
- **On receiving `unpair`:** do the same without sending it back, then close with 4410. It counts only after the handshake. An `unpair` that arrived before the peer closed the link still counts, even if it is handled after the close. It ends only the pairing whose link carried it, never a later one.
- A headset forgotten while offline gets `unknown-device` at its next connect. It must **not** delete its pairing for that, because the message is not authenticated: it stops retrying and shows "The PC no longer knows this headset. Pair again."

## 4. Handshake

### 4.1 Flow

```
headset                                    PC
  hello  { mode, deviceId, nonce, .. } ->
                                        <- challenge { pcId, nonce, codeSalt?, kind? }
  auth   { proof } ->                      checks the proof
                                        <- welcome { proof, .. }
  checks the proof
  ping ... (section 7)
```

Each side first proves itself with the secret and never sends it. The headset proves first, so that a stranger who connects to the PC learns nothing to test guesses against.

- `mode` is `pair-qr`, `pair-code` or `resume` (an already paired headset).
- Both nonces are 32 fresh random bytes from a cryptographic generator, new for each connection.
- Each side waits 10 s for the next message; the PC waits 30 s for `auth`, since the headset may be deriving a key from the code.
- Before `welcome` a message may hold at most 4096 bytes, and any type other than the one expected ends the link with `bad-message`.
- The PC may close the connection with 1009, without an `error` message, on a message of more than 8192 bytes before `welcome`.
- The PC allows 8 unauthenticated connections at once and waits 1 s before it answers a wrong proof. When all are taken, a phone may close one to let another in: the oldest of the address that holds the most, or else the oldest that has gone 2 s without a valid `hello`, or 10 s since its `hello` without a valid `auth`.
- Proofs are compared in constant time (`CryptographicOperations.FixedTimeEquals`, `crypto.timingSafeEqual`).
- The headset must check `pcId` in `challenge`: against the QR code in `pair-qr`, against the saved pairing in `resume`. On a mismatch, or a wrong proof in `welcome`, it closes the link, saves nothing and sends nothing more.
- A new authenticated link from the same headset replaces the old one, which the PC closes with 4409.

**Versions.** `hello` carries the lowest and highest version the headset speaks. The PC picks the highest that both speak and names it in `challenge`; with none in common it sends `version-unsupported`. All three numbers are part of the signed transcript, so they cannot be altered unnoticed. This document is version 1.

### 4.2 Byte construction

```
LP(x)       = length of x in bytes as uint16 big-endian || x
              Strings are UTF-8. Integers are first written as ASCII decimal ("1").

transcript  = LP("q3hud-link/1")
           || LP(protocolMin) || LP(protocolMax) || LP(protocol)
           || LP(mode) || LP(deviceId) || LP(pcId)
           || LP(headsetNonce, 32 raw bytes) || LP(pcNonce, 32 raw bytes)
           || LP(codeSalt, 16 raw bytes in pair-code; zero bytes long in the other modes)

DERIVE(ikm, salt, info) = HMAC-SHA256(key: HMAC-SHA256(key: salt, data: ikm), data: ASCII(info) || 0x01)
```

`DERIVE` equals HKDF-SHA256 (RFC 5869) with a 32-byte output. In Node use `hkdfSync('sha256', ikm, salt, info, 32)`. .NET Standard 2.1 has no HKDF class, so C# writes the two `HMACSHA256` calls. An empty `codeSalt` is still written, as `00 00`.

### 4.3 Proofs

```
ikm          = pair-qr:    pairingSecret, 16 raw bytes
               pair-code:  PBKDF2-HMAC-SHA256(ASCII(normalised code), codeSalt, 100000 iterations, 32 bytes)
               resume:     deviceSecret, 32 raw bytes
nonceSalt    = headsetNonce || pcNonce                      (64 raw bytes)
proofKey     = DERIVE(ikm, nonceSalt, "q3hud/1 proof")
headsetProof = HMAC-SHA256(proofKey, LP("headset") || transcript)
pcProof      = HMAC-SHA256(proofKey, LP("pc") || transcript)
```

The iteration count is fixed. It is not in any message, so nobody can lower it. In C# use `new Rfc2898DeriveBytes(byte[], byte[], 100000, HashAlgorithmName.SHA256)` off the main thread; its speed on the headset has not been measured.

### 4.4 Keys

```
deviceSecret = DERIVE(ikm, nonceSalt, "q3hud/1 device-secret")       pairing modes only, 32 bytes
describerKey = "q3h_" + base64url(DERIVE(deviceSecret, 32 zero bytes, "q3hud/1 describer-key"))
httpKey      = DERIVE(deviceSecret, 32 zero bytes, "q3hud/1 http-auth")
```

- `deviceSecret` is the long-term secret. Each side computes it and neither sends it. `resume` leaves it unchanged.
- `describerKey` travels in the clear over HTTP as the Bearer key. It is a one-way derivation, so it reveals neither the device secret nor the pairing secret. **Neither secret may ever be used as the Bearer key.** The key is 47 printable ASCII characters and passes `ApiKeyText.Clean` unchanged.
- The PC may store the two derived keys or compute them again.

### 4.5 Errors and close codes

An `error` message is sent first when the socket still works, then the socket is closed.

| `code` | Close | Meaning | Headset then |
| --- | --- | --- | --- |
| `bad-message` | 4400 | Not JSON, wrong type at this point, or a missing field | Reconnects with delay |
| `version-unsupported` | 4406 | No common version; has `protocolMin` and `protocolMax` | Stops: "Update the app on the PC or the headset." |
| `pairing-closed` | 4401 | No offer is open, or it expired | Stops: "Start pairing on the PC first." |
| `code-locked` | 4401 | Three wrong codes | Stops: "Too many tries. Show a new code on the PC." |
| `bad-proof` | 4401 | Wrong proof; has `attemptsLeft` in `pair-code` | Stops: "That code did not work." On `resume`: "Pair again." |
| `unknown-device` | 4401 | `resume` from a headset the PC does not know | Stops, see 3.5 |
| `timeout` | 4408 | A step or an acknowledgement took too long | Reconnects with delay |
| `too-large` | 4413 | A message over the limit | Reconnects with delay |
| `internal` | 4500 | Anything else | Reconnects with delay |

Close codes without an `error` message: 1000 (normal), 4409 (replaced by a newer link; do not reconnect), 4410 (unpaired; do not reconnect).

The PC limits what a link may have waiting. Above 4 MiB or 200 unhandled messages it stops reading until half is worked off. Above 16 MiB or 5000 it closes with `too-large`. A headset that has left more than 32 MiB unread is closed with 4500, also without an `error` message.

## 5. Documents

### 5.1 Ids

| Id | Content | C# source |
| --- | --- | --- |
| `profile/<id>` | One HUD arrangement | `Profile` |
| `notes/<listId>` | One note list | `NoteList` |
| `timer` | The shared timer | `TimerState` |
| `weather` | Weather place and unit | `WeatherSettings` |
| `prefs` | Shared preferences | fields of `AppState` |
| `scan/<id>` | One saved scan | `ScanEntry` |

The part after the slash matches `^[A-Za-z0-9_-]{1,64}$` and equals `id` in the body. Ids compare ignoring case, as `ProfileStore` and `NotesBook` do. Ids made by either side are lowercase. A `profile` whose id differs from a stored one only in case is rejected with `conflict`.

**Never synced:** `northYawDegrees`, `weatherCache`, `scan` (server address, model and switch), the API key, the pairing, `timer.defaultModeKey`, a scan's `imageFile`, the `page` option of a notes widget, the active visor mode, and PC settings such as AI keys and chats.

### 5.2 Validation

- **The sender cleans before sending.** It applies the limits and text rules below, so a valid sender is never rejected.
- **The receiver validates before applying.** On a wrong type, a missing field, an unknown enum value or a number out of range it keeps its own copy and revision, logs the document id only, and answers `sync.reject` (7.5). It never sends the bad body back. A document of a kind the link does not serve is `unknown-kind` (12.2).
- Two things are repaired rather than rejected, as built in `NotesBook.Apply`: a blank or clashing list name and blank lines (5.4).
- Applying normalises (`Profile.Normalise` and the like). If the stored result differs only by that, the revision stays as received.

Text rules, from `Core/Text/LineText.cs`. The TypeScript port must match it.

| Rule | Effect |
| --- | --- |
| **Joined** | Split at `\r \n U+0085 U+2028 U+2029`, trim each part, drop blank ones, join with one space, cut |
| **Flat** | Each `\r` and `\n` becomes a space, trim, cut |
| **Block** | `\r\n` becomes `\n`, every other break above becomes `\n`, trim the whole, cut. Line breaks stay as `\n` |
| **Cut** | At the limit, one unit earlier if that would split a surrogate pair; then trim the end |

*Trim* removes C# white space: U+0009–000D, 0020, 0085, 00A0, 1680, 2000–200A, 2028, 2029, 202F, 205F, 3000. JavaScript's `trim()` differs on two characters (it keeps U+0085 and removes U+FEFF), so the port needs its own expression. A receiver checks length and line breaks, and does not reject for white space at the ends.

### 5.3 `profile/<id>`

```json
{
  "version": 2,
  "id": "desk",
  "name": "Desk",
  "themeId": "phosphor",
  "follow": {
    "mode": "RoomPinned", "swayStrength": 1, "deadZoneDegrees": 30, "pitchDeadZoneDegrees": 15,
    "easeSeconds": 0.4, "distance": 1, "scale": 1
  },
  "groups": [
    { "id": "g-topright", "section": "TopRight", "widgets": [ { "widget": "timers", "options": { "mode": "Pomodoro" } } ] },
    { "id": "g-right", "section": "Right", "widgets": [ { "widget": "notes", "options": { "list": "To-do" } } ] }
  ]
}
```

| Field | Type and rule |
| --- | --- |
| `version` | Always `2`. `slots` (version 1) is never sent |
| `id` | Equals the document id |
| `name` | 1 to 64 characters on the wire; PC input stops at 24, like the headset's keyboard |
| `themeId` | 1 to 64 characters. An unknown theme is accepted and shows as the first theme |
| `follow` | `mode` is a `FollowMode`; the numbers are within `limits.follow` |
| `groups` | At most 32. `section` is a `SectionId` other than `Centre`. Order is the order on screen |
| `groups[].id` | 1 to 64 characters, unique across `groups` and `unplaced`. New ids: `g-<section in lowercase>`, then `-2`, `-3`. A new id's `g-<section>` stem is cut to 60 characters, so that the number fits |
| `groups[].widgets` | 1 to 8. `widget` is 1 to 32 characters; an unknown widget is kept and not shown |
| `options` | Text to text, at most 16; key 1 to 32, value 0 to 80 characters. `{}` when empty |
| `unplaced` | *Optional*, left out when empty. Same shape as `groups`, but `section` is any text up to 64 characters |

**The `page` option.** The sender removes `options.page` from every `notes` placement. On applying, the headset keeps its own `page` where the same group id and position still hold a notes widget with the same `list`. Turning a page is not an edit and must not make a new revision.

**Fit is not validated.** A profile whose section holds too much is accepted, since the headset already leaves out what does not fit. The PC must check each of its own edits with the port of `ProfileEditor.CanHold` (5.9).

**Shipped profiles** (`workbench`, `desk`, `roam`) come with both apps.

- Untouched, a shipped profile is **not a document**: it has no revision entry, is in no manifest and is never sent. This is the same as revision `t = 0`.
- The first edit makes `profile/<id>` an ordinary document.
- **Reset** is an edit whose body is the shipped arrangement. When the headset applies a body equal to its own shipped one, it uses `ProfileStore.Reset` so that no user copy is left on disk, and keeps the revision entry.
- A shipped profile cannot be deleted. A tombstone for one is refused (6.4).

**Deleting** a profile of the wearer's own is a tombstone. If it was the active one, the deleting side first sets `prefs.activeProfileId` to the first profile and sends both in one message.

**Order** is not synced. Both sides show the shipped profiles in shipped order, then the others sorted by `id + ".json"` by code unit, which is the order the headset gets from its file names after a restart. **New ids** follow `ProfileStore.UniqueId`: lowercase the name, turn each character outside `a-z0-9` into `-` (one for one, not per run), trim `-`, use `profile` if empty, cut to 32, then `-2`, `-3` until free.

### 5.4 `notes/<listId>`

```json
{
  "id": "to-do",
  "name": "To-do",
  "lines": [
    { "text": "Reply to messages", "isCheckbox": true, "done": false },
    { "text": "Top task first", "isCheckbox": false, "done": false }
  ]
}
```

| Field | Rule |
| --- | --- |
| `name` | Joined, 1 to 24 characters, unique among lists ignoring case |
| `lines` | At most 30 |
| `lines[].text` | Joined, 1 to 80 characters |
| `lines[].done` | The PC sends false when `isCheckbox` is false |

**List ids** are a slug of the name at creation, by one rule in both languages:

1. Lowercase the name (invariant).
2. Turn each run of characters outside `[a-z0-9]` into one `-`.
3. Trim `-` at both ends. If nothing is left, use `list`.
4. Cut to 32 characters, then trim a trailing `-`.
5. If a live list has that id, append `-2`, then `-3` and so on. The suffix comes after the cut, so an id may be about 35 characters long.

An existing unique id never changes, also not on rename. Cases are in `noteListIds.cases` (`Bench` → `bench`, `To-do` → `to-do`, `"  Été 2026! "` → `t-2026`). Only the creating side computes an id. A deleted list's id may be used again; its new revision follows the tombstone's (6.2).

Two lists created apart under one name get one id and so are one document, and the newer replaces the older.

**What the headset repairs on arrival:**

- A name that another list has becomes `Name 2`, `Name 3`, with the name cut so that the whole fits 24 characters (`noteNameClash.cases`). The headset then gives the document a new revision and sends it back with the new name. **Only the headset does this.** The PC stores two lists of one name until the correction arrives. Names are compared once all the note lists and note tombstones of the message are in place, so a name that one document of a message frees can be taken by another. Lists that did not arrive keep their names; of two arriving lists with one name, the first in apply order keeps it.
- A blank name keeps the list's present name, or becomes `To-do` for a new list.
- Blank lines are dropped.

The PC applies the last two rules to its own input, so it never sends such a body.

**The `list` option** of a notes widget is a list **name**. It is resolved by name, then by id, both ignoring case. If neither matches, the headset shows its first list and creates nothing. A side that renames a list must also change the `list` option in every profile that names it and send all of these documents in one message.

**The `skin` and `show` options** of a `resources` widget. `skin` is one of the values listed in `hud-contract.json`. `show` is an `enumList`: ids of readings, also listed there, separated by commas with no spaces and no repeats. Empty or absent means all of them. On reading, unknown ids are ignored and a repeat is dropped; if no id is known, all readings are shown.

**The last list** cannot be deleted; a tombstone for it is refused (6.4). **Order** of lists is not synced: the headset uses its own, the PC sorts by name ignoring case.

### 5.5 `timer`

```json
{
  "mode": "Countdown", "running": true, "durationMs": 600000, "anchorUtcMs": 1798675200000, "accumulatedMs": 0,
  "label": "Glue", "phase": "Work", "workMs": 1500000, "breakMs": 300000, "completedPomodoros": 0,
  "alertPending": false, "alertDueUtcMs": 0
}
```

| Field | Rule |
| --- | --- |
| `mode`, `phase` | `TimerMode`, `PomodoroPhase` |
| `durationMs`, `workMs`, `breakMs` | 1000 to 86400000 |
| `anchorUtcMs`, `alertDueUtcMs` | Link time, at least 0; 0 means none |
| `accumulatedMs` | At least 0 |
| `label` | Flat, at most 40 characters |
| `completedPomodoros` | 0 to 2147483647 |

All fields of `TimerState` but `defaultModeKey`, of which the headset keeps its own value when it applies a document. See section 8 for edits.

### 5.6 `weather` and `prefs`

```json
{ "placeName": "Leeds, England, United Kingdom", "latitude": 53.79648, "longitude": -1.54785, "hasLocation": true, "unit": "Celsius" }
```

`placeName` is Flat, at most 120 characters. `latitude` is −90 to 90, `longitude` −180 to 180, `unit` a `TemperatureUnit`. When `hasLocation` is false the name is `""` and both numbers are 0. If the place or unit changed, the headset drops its cached forecast and fetches again. The PC finds places with the same Open-Meteo search and writes `placeName` as "Name, Region, Country" without empty parts.

```json
{
  "activeProfileId": "workbench", "use24Hour": true, "brightness": 1, "effectsEnabled": true, "soundEnabled": true,
  "brightRoom": false, "visor": { "curveRadius": 0.8 },
  "glow": "Full", "displayTexture": "Full", "glass": "Full", "motes": "Low"
}
```

Each field has the name and place it has in `AppState`. `brightness` is 0.3 to 1, `visor.curveRadius` 0.6 to 1. `activeProfileId` is a profile id. If the headset does not have that profile, it applies the rest, keeps its active profile, and sends `prefs` back with a new revision.

`glow`, `displayTexture`, `glass` and `motes` are *optional* `EffectLevel` values: `"Off"`, `"Low"` or `"Full"`. A headset that receives `prefs` without one of them keeps its own value. The PC reads an absent one as its default: `"Low"` for `motes`, `"Full"` for the others. A peer from before these fields ignores them.

### 5.7 `scan/<id>`

```json
{
  "id": "3f2a9c0e5b7d4e1f8a6b0c9d8e7f6a5b",
  "savedUtcMs": 1798675100000,
  "label": "scissors",
  "confidence": 0.87,
  "distanceMetres": 0.62,
  "description": {
    "name": "Scissors", "category": "Hand tool", "summary": "General-purpose scissors with plastic handles.",
    "details": ["Stainless steel blades"]
  },
  "notes": "Left drawer.\nNeeds sharpening.",
  "tags": ["tool", "bench"],
  "picture": { "sha256": "75dc4d75228f62d8d9f134cef2af43d444a0bbbc3a103709aa1c8476c8f19412", "bytes": 48211 }
}
```

| Field | Rule | The PC may edit |
| --- | --- | --- |
| `savedUtcMs` | At least 0 | no |
| `label` | Flat, at most 80 characters | no |
| `confidence` | 0 to 1 | no |
| `distanceMetres` | 0 to 1000; 0 is unknown | no |
| `description.name`, `category`, `summary` | Flat; at most 60, 40, 400 characters | yes |
| `description.details` | At most 6, each Flat and 1 to 160 characters | yes |
| `notes` | Block, at most 400 characters. **New field** | yes |
| `tags` | At most 8. Each: Flat to 24 characters, then lowercase; empty and repeated ones dropped, first kept. **New field** | yes |
| `picture` | *Optional*, left out when there is none. `sha256` is hex of the JPEG file, `bytes` its size | no |

`imageFile` is local to the headset and never sent; the picture is addressed by the scan id. When the headset applies a document for a scan it has, it takes only the editable fields. For a scan it does not have (after a reinstall) it takes the whole document and downloads the picture. Only the headset creates scans.

A headset still waiting to download a scan's picture sends the `picture` it was given. If it has a picture file it cannot read, it does not send the document on that link; a later change or the next manifest offers it again.

**Cap.** The headset holds 200 scans. When a new one, or one from the PC, makes more, it removes the oldest by `savedUtcMs`. This is an ordinary delete with a tombstone, so **it also removes that scan and its picture from the PC**. That is accepted for the MVP. The PC never evicts.

### 5.8 Pictures

After applying scan documents the PC lists the scans whose picture it lacks in `pictures.want`. The headset uploads them one at a time with PUT and skips any it no longer has. The PC asks again on the next connect, not sooner. In the other direction the headset simply GETs what it lacks. Deleting a scan deletes its picture on both sides.

### 5.9 Layout rules on the PC

The PC ports `SectionFlow.Arrange`, `WidgetDefinition.FormIn`/`MinSize` and all of `ProfileEditor` from the C# source, with the values in `hud-contract.json` and the same refusal sentences.

- **Room.** Sizes of the widgets already in the section (skipping ones with no form there, and ones that are being moved) come first, then the incoming ones. An incoming widget with no form for the section gives `CannotGoThere`. `Centre` gives `KeptClear`.
- **Arrange.** `used = 6 × (count − 1)` plus the sum of minimum heights (Vertical) or widths (Horizontal). It fails if any item is larger than the section in either direction, or if `used` exceeds the section, each with a tolerance of 0.01.
- **Placing.** A lone item fills the section. Vertical: full width, minimum height, from the top edge down, or from the bottom edge up in the three `Bottom` sections. Horizontal: full height, minimum width plus an equal share of the spare width, left to right.

## 6. Revisions

### 6.1 Order

A revision is `{ "t": 1798675200000, "d": "hs_0011223344556677" }`: link time of the edit, and the device that made it. Compare `t` as a number, then `d` by code unit (`string.CompareOrdinal`, JavaScript `<`). The greater one wins, whole document against whole document. A tombstone has a revision and competes like any other. `t` above 4102444800000 (year 2100) is invalid.

### 6.2 Making one

```
Next(previous, now, device) = { t: previous == null ? now : max(now, previous.t + 1), d: device }
```

`previous` is the stored revision of that id, including a tombstone's. `now` is link time. The result never exceeds the largest valid time. An edit of a document whose stored revision lies in the future therefore gets `previous.t + 1`, which 6.5 lets through.

- Make a new revision only when the synced body changed. A save that changes nothing, or only fields that are never synced, makes none.
- **Automatic timer changes** (a countdown ending, a Pomodoro phase turning, a profile's default mode being applied) call `Next` with `now = 0`, giving `previous.t + 1`. A timer reset on the PC while the headset slept then still wins when the headset wakes and finishes the old countdown.
- **A change found at startup** (content that differs from its stored hash) is stamped like an automatic change, `previous.t + 1`; with no stored revision, `t = 1`. It may be a received edit whose revision was not saved.
- **When the headset's clock offset moves by more than 1 s** while the timer runs or has an alert due, the headset restamps `timer` with `previous.t + 1` and sends it, so that the PC has its times in the new link time.

### 6.3 Untouched content

- Content as the app first creates it has `t = 0`, so any real edit beats it. The headset uses `{ t: 0, d: <its id> }`; the PC uses `{ t: 0, d: "" }`.
- The PC's `t = 0` documents are placeholders so that its screens work before pairing. They are never in a manifest and never sent, and any document from the headset beats them. After its first complete sync the PC deletes note lists that are still `t = 0` with an empty `d`.
- **First link start on a headset already in use** (no revision file has ever existed): each document whose body equals the default gets `t = 0`; every other gets `t = linkNow`, assigned after the clock is measured. The wearer's real notes then beat edits tried out on the PC before pairing.
- If `state.json` is missing or unreadable, the documents that live in it start at `t = 0`. If the revision file itself exists but is unreadable, all documents start at `t = 0`.

### 6.4 Tombstones

- A tombstone is made **only for a delete seen while the app runs**. A document with a revision entry that is simply absent at startup was lost, not deleted: drop its entry, and the peer will send it again.
- `timer`, `weather` and `prefs` cannot be deleted. A tombstone for one is rejected with `invalid`.
- **A refused delete.** A tombstone that wins but cannot be carried out (a shipped profile, the last profile, the last note list) is answered by keeping the local copy, giving it `Next(tombstone's revision, now, own id)` and sending it. No `sync.reject` is sent. A shipped profile that the receiver holds no revision for is not a document: the tombstone is ignored.
- Kept for 90 days after `t`, at most 1000, oldest dropped first. A device that stays away longer may bring a deleted document back. The exception is a phone's tombstone stamped before it had synced (12.1).

### 6.5 Revisions in the future

A clock that was wrong and then corrected leaves revisions ahead of link time. With `skew` = 10 minutes (`maxFutureSkewMs`) and `held` the receiver's stored revision of that id, a tombstone's included:

```
TooFarAhead(incoming, held, now) = incoming.t > max(now, held == null ? 0 : held.t) + skew
Repaired(mine, theirs, now, device) = TooFarAhead(mine, theirs, now) ? Next(theirs, now, device) : none
```

- **Receiving.** An incoming revision that is `TooFarAhead` is invalid: answer `sync.reject` with `invalid` and do not store it. Otherwise one bad clock could make a document unbeatable. Once both sides hold a future revision, the next edit (`t + 1`) is accepted, so the document stays usable while real time catches up.
- **Repairing.** On receiving the peer's manifest, and before working out what to send, a side runs `Repaired` on each of its entries, tombstones included, with `theirs` the peer's revision of that id (none if it is not listed). Where there is a result, it replaces the stored revision; the body or tombstone stays as it is. The entry is then newer than the peer's and is sent as usual (7.1). This must not be done before the peer's manifest is known.
- A revision the peer holds too, or has gone past, is never lowered: the peer's copy would then be the one too far ahead. `Repaired` leaves both cases alone, and it can give a result on at most one of the two sides.
- It does not matter which device made the revision. After one side is replaced or loses its revision file, the other may hold a future revision that came from a device no longer there to repair it.
- `t = 0` (6.3) is never in the future. A real edit with a repaired revision beats it.
- The repaired copy wins over the peer's, as its future revision would have. Which of the two was really edited last cannot be known.

## 7. Sync

### 7.1 Sequence

```
1. handshake (section 4)
2. headset: 5 pings, one after another -> offsetMs
3. headset: sync.manifest
4. PC:      sync.manifest, on receiving the headset's
5. both:    sync.docs ... then sync.done, each on receiving the other's manifest
6. both:    sync.docs for each change from then on
```

A manifest lists every document and tombstone the side holds. On receiving it, a side first repairs revisions the peer would refuse (6.5), then sends each document that the peer lacks or holds with a lower revision. The PC repairs before it sends its own manifest, which then lists the repaired revisions; the headset's manifest has already gone out, which does no harm. Nothing is requested: each side works out its own half. A side may send live changes at any time after its own manifest, also before `sync.done`; the revision rule makes the order harmless.

### 7.2 Ping, pong and the clock

The headset sends `ping` every **15 s**; the PC answers `pong` at once. This is required. WebSocket control frames must not be relied on. A side that has received nothing for **45 s** closes the link.

For each pong, with `t0 = sentMs` and `t1` the headset's clock on arrival: `rtt = t1 − t0`, `offset = pcMs − (t0 + t1) / 2`, rounded. After connecting, the headset takes the offset of the sample with the smallest `rtt` of the five. Later it does the same over the last five, and adopts the result only if it differs from the present offset by more than 100 ms. With a phone paired, `ping` may carry `linkMs` (12.3).

### 7.3 Sending

- Order: live documents before tombstones; within each, by kind `profile, notes, timer, weather, prefs, scan`, then by id.
- At most 50 documents a message, aiming at 256 KiB. **No message may exceed 1 MiB** and no document body 64 KiB, in UTF-8 bytes. The socket carries text frames only, without compression. Messages may arrive in fragments.
- Changes that belong together (a rename and the profiles that name the list; a deleted active profile and `prefs`) go in one message.
- The PC sends a change at once, but waits for 250 ms of quiet while a slider or text field is being used. The headset sends within about a second.
- `seq` counts a side's `sync.docs` messages on this link, from 1.
- A message never names one document twice; ids compare ignoring case (5.1). A receiver answers a `sync.docs` that does, or that has more than 50 documents, with `bad-message`.

### 7.4 Receiving

For each document in the message, in the order `profile, notes, timer, weather, prefs, scan` and upserts before tombstones within a kind:

1. Validate (5.2). If it fails, note it for `sync.reject` and go on with the others.
2. Compare revisions. If the received one is too far ahead (6.5), note it for `sync.reject`. If the local one is equal or greater, ignore the document.
3. Apply it and store its revision **exactly as received**. It is not a local edit: do not make a new revision and do not send it back. The headset does forward it to the other server (12.4).

A bad document does not stop the rest of the message. The headset rebuilds its HUD once, after the whole message. Then answer `sync.reject` if anything was rejected, then always `sync.ack`.

`sync.ack` means the message was dealt with, not that every document was newer. If one does not come within 30 s, close with 4408; the next connect repairs everything through the manifests, so nothing is resent on the same link.

### 7.5 Rejected documents

| `code` | Meaning |
| --- | --- |
| `invalid` | Missing field, wrong type, unknown enum value, number out of range, or a revision too far ahead (6.5) |
| `limit` | Too long or too many |
| `id-mismatch` | `body.id` differs from the document id |
| `conflict` | A profile id that differs from a stored one only in case. A tombstone counts as a stored one |
| `unknown-kind` | An id this version does not know, or a kind the server does not serve (12.2) |
| `too-large` | Body over 64 KiB |
| `storage-failed` | Valid, but could not be saved |

The sender keeps its own copy and revision, does not send that revision again on this link (a revision that was too far ahead is repaired on the next one, 6.5), and lets the user know (the PC shows it on the document; the headset logs the id and code). Neither side may answer a rejection with a rejection.

A side acts on a rejection only for the latest revision it sent of that document, in a message not yet acknowledged; others are ignored. It forgets a rejection when it applies a newer version from the peer.

### 7.6 Reconnecting

The headset connects when the app starts, resumes or regains the network. After a failure it waits 1, 2, 5, 10, then 30 s each time. It tries the last address that worked first, then the others. `welcome` lists the PC's present addresses and the headset saves them. If the PC has none of the known addresses any more, the wearer pairs again. For a phone's addresses, see 12.1.

### 7.7 Notes for the headset (not visible on the wire)

- A simple way to find edits: keep, beside each revision, a hash of the synced body in **local** time. After a save, build the body again and compare. This covers every existing place that changes state. Hashing the wire form of the timer would make a new edit whenever the clock offset moved.
- After applying the active profile, `HudApp.Active` must be fetched from the store again, then `Rig.Apply` and `Rebuild`.
- Update an existing `NoteList` or `ScanEntry` object in place: widgets and an open keyboard hold references to it.
- Key the revision index ignoring case, and list each id in the spelling of the document stored last.
- Save the revision index as soon as a delete is recorded and the content is saved.

## 8. Timer edits

The PC ports `TimerEngine` (`Start`, `Pause`, `Reset`, `SetMode`, `SetCountdown`, `Update`, `Acknowledge`, `ElapsedMs`, `RemainingMs`) and changes the timer only through it, never by setting fields freely. With `now` in link time:

1. Take the stored timer and run `Update(state, now)` on a copy, so that a countdown which has ended is treated as ended.
2. Apply one action from the table.
3. If the body changed because of the action, store it with `Next(previous, now, pcId)` and send it.

| Action | Fields it sets | Refused when |
| --- | --- | --- |
| Start | `anchorUtcMs = now`, `running = true`. A finished countdown first gets `accumulatedMs = 0` and its alert cleared | already running |
| Pause | `accumulatedMs = elapsed`, `running = false` | not running |
| Reset | `running = false`, `accumulatedMs = 0`, `anchorUtcMs = now`, `phase = Work`, alert cleared. `completedPomodoros` stays | |
| Set mode | `mode`, then Reset | |
| Set countdown | `mode = Countdown`, `durationMs` (1000 to 86400000), then Reset | |
| Set label | `label` | |
| Set Pomodoro lengths | `workMs`, `breakMs` (1000 to 86400000) | mode is Pomodoro and the timer is running or `accumulatedMs > 0` |
| Acknowledge | `alertPending = false` | no alert is pending |

"Alert cleared" means `alertPending = false` and `alertDueUtcMs = 0`.

- `alertPending = true`, a higher `completedPomodoros` and a changed `phase` may come only from step 1.
- For display the PC runs `Update` on a copy and **neither stores nor sends** the result. While both are connected, only the headset writes automatic changes.
- On receiving a timer the headset stores it and lets `TimerService.Tick` act: an ended countdown raises its alert as overdue, and a cleared `alertPending` withdraws an alert on screen.

## 9. Message list

Each WebSocket message is one JSON object with a `type`.

**1. `hello`** (headset → PC). `deviceName` and `appVersion` are for display, at most 40 characters.

```json
{ "type": "hello", "protocolMin": 1, "protocolMax": 1, "mode": "pair-qr", "deviceId": "hs_0011223344556677", "deviceName": "Quest 3", "appVersion": "0.1.0", "nonce": "ICEiIyQlJicoKSorLC0uLzAxMjM0NTY3ODk6Ozw9Pj8" }
```

**2. `challenge`** (PC → headset). `codeSalt` is present only in mode `pair-code`. *Optional* `kind`: see 12.1.

```json
{ "type": "challenge", "protocol": 1, "pcId": "pc_ffeeddccbbaa9988", "pcName": "Workshop PC", "nonce": "QEFCQ0RFRkdISUpLTE1OT1BRUlNUVVZXWFlaW1xdXl8", "codeSalt": "oKGio6SlpqeoqaqrrK2urw" }
```

**3. `auth`** (headset → PC). `proof` is `headsetProof`: 32 bytes, 43 characters.

```json
{ "type": "auth", "proof": "<43 characters of base64url>" }
```

**4. `welcome`** (PC → headset). `proof` is `pcProof`. `addresses` holds 1 to 4 local IPv4 addresses, best first. *Optional* `docKinds`: see 12.2.

```json
{ "type": "welcome", "proof": "<43 characters of base64url>", "addresses": ["192.168.1.20", "10.0.0.5"], "port": 47800, "appVersion": "0.1.0" }
```

**5. `ping`** (headset → PC). `sentMs` is the headset's own clock. *Optional* `linkMs`: see 12.3.

```json
{ "type": "ping", "sentMs": 1798675199500 }
```

**6. `pong`** (PC → headset). `sentMs` is copied from the ping; `pcMs` is the PC's clock.

```json
{ "type": "pong", "sentMs": 1798675199500, "pcMs": 1798675200012 }
```

**7. `sync.manifest`** (both, once per link). Tombstones are listed like the rest.

```json
{ "type": "sync.manifest", "docs": { "timer": { "t": 1798675200000, "d": "hs_0011223344556677" }, "notes/bench": { "t": 0, "d": "hs_0011223344556677" } } }
```

**8. `sync.docs`** (both). Each entry has `id`, `rev` and exactly one of `body` or `"deleted": true`.

```json
{ "type": "sync.docs", "seq": 3, "docs": [
  { "id": "notes/bench", "rev": { "t": 1798675200500, "d": "pc_ffeeddccbbaa9988" }, "body": { "id": "bench", "name": "Bench", "lines": [ { "text": "Unplug iron when done", "isCheckbox": true, "done": true } ] } },
  { "id": "scan/3f2a9c0e5b7d4e1f8a6b0c9d8e7f6a5b", "rev": { "t": 1798675200501, "d": "pc_ffeeddccbbaa9988" }, "deleted": true }
] }
```

**9. `sync.done`** (both, once per link). The answer to the peer's manifest has been sent. `count` is how many documents that was.

```json
{ "type": "sync.done", "count": 12 }
```

**10. `sync.reject`** (both). `seq` is that of the `sync.docs` message. `message` is at most 200 characters, for the log, and must not quote content.

```json
{ "type": "sync.reject", "seq": 3, "docs": [ { "id": "notes/bench", "rev": { "t": 1798675200500, "d": "pc_ffeeddccbbaa9988" }, "code": "limit", "message": "lines: more than 30" } ] }
```

**11. `sync.ack`** (both).

```json
{ "type": "sync.ack", "seq": 3 }
```

**12. `pictures.want`** (PC → headset). Scan ids, at most 200.

```json
{ "type": "pictures.want", "ids": ["3f2a9c0e5b7d4e1f8a6b0c9d8e7f6a5b"] }
```

**13. `unpair`** (both).

```json
{ "type": "unpair" }
```

**14. `error`** (both; followed by a close). `attemptsLeft` comes only with `bad-proof` in `pair-code`; `protocolMin` and `protocolMax` only with `version-unsupported`.

```json
{ "type": "error", "code": "bad-proof", "message": "The proof was wrong.", "attemptsLeft": 2 }
```

**15. `sensors.sub`** (headset → phone). Phone links only; see 12.5.

```json
{ "type": "sensors.sub", "groups": ["location", "heading", "steps", "battery", "signal"], "locationRate": "live" }
```

**16. `sensors.data`** (phone → headset). Phone links only; see 12.5.

```json
{ "type": "sensors.data", "v": 1, "atMs": 1798675200000, "location": { "lat": 53.79648, "lon": -1.54785, "accuracyM": 4.5, "altitudeM": 63.2, "speedMps": 1.4, "courseDeg": 271.5, "fixMs": 1798675199600 }, "heading": { "magneticDeg": 268.25, "trueDeg": 267.5, "accuracy": "high" }, "steps": { "today": 4210, "sinceMs": 1798639200000 }, "battery": { "percent": 81, "charging": false }, "signal": { "network": "cell", "generation": "5g", "bars": 3 } }
```

**17. `sensors.align`** (phone → headset). Phone links only; see 12.5.

```json
{ "type": "sensors.align", "atMs": 1798675200000 }
```

After the handshake an unknown `type` is ignored. A known type with a missing or wrong field outside a document body is `bad-message`. The exception: an invalid sensor message is dropped and the link stays open (12.5).

## 10. Known weaknesses

Accepted for the MVP. The user documentation should say the first three.

- **Traffic is not encrypted, and messages after the handshake are not signed.** Anyone who can read the network sees notes, pictures and the describer key, and with that key can use the PC's AI provider until the pairing is removed. The phone's location also crosses the network unencrypted. Anyone who can alter traffic can alter documents. The signed handshake keeps strangers from connecting; it does not protect against someone in the middle.
- **The typed code is weaker than the QR code.** It holds 40 bits, against 128. The long-term secret is derived from it (4.3, 4.4), and the only other inputs are nonces and a salt that travel in the clear. Someone who records the pairing can therefore try codes offline, with no limit on time or attempts, and on success knows the device secret. PBKDF2 makes each guess cost 100000 iterations, which makes this expensive but not impossible. The three attempts and five minutes stop only guessing against the PC itself. A false PC at a mistyped address gets the same chance.
- **A QR code that is photographed while valid** lets someone pair first. A photo together with a recording of the pairing reveals the device secret, also later.
- Newest edit wins for a whole document: two edits to one note list made apart keep only the later.
- A device with a wrong clock distorts which edit counts as newest until its offset is measured.
- **Two servers with clocks far apart can undo an edit.** When the PC's and the phone's clocks differ by more than the 10-minute future limit, pairing the second server makes the headset lower the revisions that look too far ahead (6.5). If the wearer then edits such a document while the other server is away, that server may on its return restamp its older copy above the edit, and the older copy wins on all three devices. This is accepted for this version; it needs clocks more than 10 minutes apart. The intended fix is for the headset to remember the replaced revision and restamp its own later edit above it.
- **The headset names itself before the server has proved itself.** Every `hello`, also on `resume` to a remembered address or the gateway, carries the headset's `deviceId`, device model and app version, so whatever answers there learns them. The `deviceId` is stable and required, so it can identify this headset across networks.

## 11. Clarifications

Settled while the first implementations were written. Both languages follow them.

- **Manifest entries carry no deleted flag.** Only the revision is compared, so a side does not need to know whether the peer's entry is a tombstone to decide what to send.
- **QR addresses are IPv4 only**, written as four plain decimal numbers. `10.1` and `010.0.0.1` are invalid even though some parsers accept them.
- **Any repeated parameter in the pairing URI makes it invalid**, unknown ones included. Checks run in this order: repeated parameter, then version, then the other fields. A missing `v` is `invalid`, not `version-unsupported`.
- **The PC name `n` is shortened by code points**, and lone surrogates are dropped.
- **Typed codes:** only U+0020 and `-` are removed, and only ASCII letters are uppercased.
- **A picture request with a missing or malformed signing header is answered as `bad-signature`.** Remembered nonces are keyed by their decoded bytes.
- **On resume** the stored device secret is the input key material. `deriveDeviceSecret` runs only when pairing.
- **Tombstone cleanup** (the 90-day expiry and the 1000 cap) runs when a side builds its manifest.
- **A revision more than 10 minutes ahead of both link time and the receiver's own revision is invalid**, and a side replaces such revisions of its own once it knows the peer's manifest (6.5). A paired peer could still move a revision forward in steps of 10 minutes; that is accepted, because later edits follow it. A side never creates a revision above the largest valid time.
- **A document id that does not parse is invalid**, for tombstones as well as bodies, before anything else is checked.
- **A body that cannot be read** (nested too deeply to walk, for example) is rejected as `invalid`, never thrown.
- **The reject code for an id that does not parse is `unknown-kind`**, as in 7.5. "Invalid" above describes the outcome, not the code.
- **Timer refusals** (already running, not running) are reported to the caller as refused edits; nothing is sent.

## 12. A phone as the second server

A phone may take the PC's role on a link of its own. The headset then holds up to two links, one to a PC and one to a phone, each optional and each with its own pairing, connection, `seq`, acknowledgements and reconnect delays. **Every rule this document gives for the PC holds for the phone too, except where this section says otherwise.** "Server" means either. The field names `pcId`, `pcName` and `pcMs` stay and mean the server's; the proof role stays `pc`.

A PC and a headset built before this section keep working with each other. Before a phone is paired, the headset app and the PC app must both be updated: an older PC refuses documents whose revision names a `ph_` device.

### 12.1 Peer kind and pairing

- A phone's device id is `ph_` and 16 lowercase hex digits. The `d` of a revision may be `hs_`, `pc_` or `ph_`; ties break by code unit as before, so `hs_` < `pc_` < `ph_`.
- `challenge` has an *optional* `kind`: `"pc"` (meant when absent) or `"phone"`. `kind: "phone"` requires a `ph_` id in `pcId`; `"pc"` or absent requires a `pc_` id. Anything else is `bad-message`. A phone always sends it.
- The QR payload has an *optional* `k`, written after `i`. Its only value is `phone`; any other value, `pc` and empty included, makes the payload `invalid`. With `k=phone`, `i` must be a `ph_` id; without `k`, a `pc_` id. The 130-character limit holds, which leaves a phone 14 encoded characters for `n` with two addresses of full length.
- A phone draws the code as large as its screen allows, with error correction M, black on white and a quiet zone of 4 modules, and asks the wearer to hold it about 25 cm from the headset. The 12 cm rule of 3.2 is for the desktop.
- The addresses in the QR code and in `welcome` come from the phone's hotspot or Wi-Fi interface, never from a mobile-data interface.
- Until a phone has completed its first sync with a headset (`sync.done` sent both ways), its own edits are stamped `Next(previous, 0, id)`, so `t` = 1, 2 and so on: they beat untouched content (6.3) and lose to any real edit. It keeps its tombstones until then, and remembers that it has synced across restarts and after forgetting the pairing. A document whose headset version the phone refused (before the first sync, or over content the phone never edited) goes on being stamped this way until the phone takes a version of that id. A tombstone stamped this way has no age: the 90-day expiry of 6.4 does not apply to it.
- The headset keeps one pairing per kind. Pairing a phone never replaces the PC, nor the reverse. A phone is paired with one headset.
- Pairing a phone does not touch the scan server settings (step 2 of 3.4), and neither does forgetting one. A phone answers 404 on every HTTP route but `/link`.
- The phone's address changes between networks. For a phone the headset keeps the last 8 addresses, most recently working first, and merges `welcome.addresses` into them instead of replacing them. When all fail it tries the gateway of its own Wi-Fi network, which on a hotspot is the phone, if that address passes the rule of section 2. The handshake proves whether it is the paired phone.
- The phone's address is not stable, so a refusal at a remembered address or the gateway that arrives before the server has proved itself, `unknown-device` included, does not stop the headset retrying (unlike 3.5 and 4.5); it waits the reconnect delays and tries again, and reports that the phone could not be reached if a remembered address was merely unreachable. A gateway that does not answer does not count: when every remembered address answered with a refusal, the headset reports the refusal. A pairing attempt still ends at the first refusal.

### 12.2 Served kinds

`welcome` has an *optional* `docKinds`: the document kinds the server holds, as a list of text. Absent means all. Unknown and repeated entries are ignored. A phone sends `["profile","notes","timer","weather","prefs"]` (`phoneDocumentKinds`).

- The headset leaves every other kind out of its manifest on that link, never sends one, and ignores one in the server's manifest.
- A document or tombstone of a kind the link does not serve is rejected with `unknown-kind`, by either side, before its body is looked at. The link stays open.
- A server that does not serve `scan` never sends `pictures.want`, and is never asked for or sent a picture.

### 12.3 One link time

Link time is the clock of the **authority**: the PC while a PC is paired and `offsetMs` has been measured on its link, connected or not; otherwise the phone. The headset keeps **one** stored `offsetMs`, and only measurements on the authority's link change it (7.2). It measures the other link too, but does not use the result while that peer is not the authority.

- `ping` has an *optional* `linkMs`: the headset's `linkNow` at the moment of `sentMs`. The headset sends it on **every ping to the phone while a PC is paired and `offsetMs` has been measured on the PC's link**, and otherwise leaves it out. It never sends it to a PC, which ignores it.
- `pong.pcMs` is always the server's own unadjusted clock.
- The phone keeps `linkOffsetMs`, 0 at first, and on each ping, before it answers:
  - without `linkMs`: `linkOffsetMs = 0`;
  - with it: `sample = linkMs − own clock`. It adopts the sample if this is the first ping of the connection or the ping before had no `linkMs`; otherwise only if it differs from `linkOffsetMs` by more than `clockOffsetDeadbandMs`.
- The phone uses `own clock + linkOffsetMs` for revisions, the future-skew check, tombstone ages and timer times. It stores `linkOffsetMs` and keeps using it while not connected. A new pairing starts at 0.
- Timer times on the wire are always in link time.
- When the authority changes (a PC is first measured, forgotten or replaced by another), the headset takes its offset from the new authority's link as soon as it has samples there, at once if that link is up. If the offset moves by more than 1 s, the timer rule of 6.2 applies.
- A phone whose link time moves by more than 1 s before the manifests are exchanged adds the difference to `anchorUtcMs` and, if not 0, `alertDueUtcMs` of a running or alerting timer that it made and the headset's manifest does not hold at that revision or later, with `previous.t + 1`. Every other timer is the headset's to restamp.

### 12.4 Forwarding

Servers never talk to each other; the headset carries documents between them.

- When the headset **applies** a document or tombstone from one server, it sends the same one, **with its revision unchanged**, to the other server if that link is up, has sent its manifest, and serves the kind. Documents applied from one message are forwarded together. A document that was ignored or rejected is not forwarded.
- Where the headset made a new revision in answer (5.4, 5.6, 6.4), it sends that new revision to **both** servers in place of the original.
- The headset's own edits go to both servers with one revision.
- It never forwards back to the server a document came from. That server ignores an equal revision anyway (7.4), so nothing can loop.
- A server that is away catches up from its next manifest.
- For the timer, the phone is a server like the PC (section 8): while the headset is connected, only the headset writes automatic changes.

### 12.5 Sensor messages

Three messages, valid only after `welcome` and only on a link whose server said `kind: "phone"`. On any other link they are ignored. They have no `seq` and no reply, are never stored or forwarded, and their content is **never logged**. They count as received traffic for the 45 s rule.

An invalid one is **dropped whole, and the link stays open**; this is the exception to the `bad-message` rule of section 9. What went before stays in force. Unknown fields and unknown groups are ignored, and null is absent.

**`sensors.sub`** (headset → phone) says which groups the headset wants. It replaces the subscription before it; an empty list stops the feed. Repeated names count once. A new connection starts with no subscription, so the headset sends it again. The phone runs only the sensors of wanted groups (the step counter excepted, see below).

*Optional* `locationRate`: `"live"` (meant when absent), a fix about every second, or `"slow"`, a low-power rate that is enough for weather. At that rate the phone takes a fix about every `slowLocationIntervalMs` (5 minutes), by time and with no distance filter, so that a phone at rest still sends fresh ones. It matters only when `location` is wanted. The headset asks for `"slow"` only when nothing on the HUD needs `"live"`.

**`sensors.data`** (phone → headset) is sent only while the subscription is not empty, at most once every `sensorIntervalMs`. `v` (`sensorDataVersion`) and `atMs`, the phone's own clock, are required. Every group, and every field in a group, is optional.

- A group that is present replaces the whole group held before; a field missing from it is unknown. An empty group says that all of it is unknown, for example after a permission was withdrawn.
- A group that is absent changes nothing. The headset treats a group as unknown when it has not arrived for `sensorStaleAfterMs` by the headset's own clock. The time counts from when the message was received, not from when it was processed.
- So the phone repeats the latest reading of every wanted group in each message, sent every `sensorIntervalMs`, also when nothing changed. The exception: when only `location` is wanted, at the `"slow"` rate, it may send only on a new fix. The weather's use of a fix does not follow the staleness rule.
- The headset does not show a position as current when its fix is more than three times `slowLocationIntervalMs` old. A position repeated without `fixMs` keeps the time it first arrived.
- The phone leaves out a value it does not have, one that is not finite, and one outside the range below; it never cuts one to fit. It rounds integer fields.
- `lat` and `lon` come together: one without the other is invalid.
- The phone may repeat an old position, and `fixMs` says how old: the age is `atMs − fixMs`. It leaves out `speedMps` and `courseDeg` when the fix is older than `sensorMotionMaxAgeMs`.

| Group | Field | Type and range | Meaning |
| --- | --- | --- | --- |
| `location` | `lat`, `lon` | number, −90 to 90 and −180 to 180 | Degrees |
| | `accuracyM` | number, 0 to 100000 | Radius of the position's error |
| | `altitudeM` | number, −1000 to 20000 | Metres above sea level |
| | `speedMps` | number, 0 to 500 | |
| | `courseDeg` | number, 0 to 360 | Direction of travel from true north |
| | `fixMs` | integer, at least 0 | Phone clock at the fix |
| `heading` | `magneticDeg`, `trueDeg` | number, 0 to 360 | Where the top edge of the phone points; 360 is 0 |
| | `accuracy` | `"low"`, `"medium"`, `"high"` | |
| `steps` | `today` | integer, 0 to 1000000 | Steps counted today while sharing was on |
| | `sinceMs` | integer, at least 0 | Phone clock when today's count began |
| `battery` | `percent` | integer, 0 to 100 | |
| | `charging` | boolean | |
| `signal` | `network` | `"none"`, `"wifi"`, `"cell"` | What carries the phone's internet |
| | `generation` | `"2g"`, `"3g"`, `"4g"`, `"5g"` | Sent only with `"cell"`; ignored otherwise |
| | `bars` | integer, 0 to 4 | |

The step counter counts only while registered, so it may stay registered while the phone is sharing, whatever the subscription.

**`sensors.align`** (phone → headset) is sent once when the wearer presses Align on the phone. `atMs` is the phone's clock. The phone does not repeat it, nor send it later if the link is down. If the subscription is not empty, the phone first sends a `sensors.data` carrying `heading`, wanted or not, waiting up to 1.5 s for a reading, and then sends `sensors.align`. With an empty subscription it sends only `sensors.align`, and no `sensors.data`. The headset acts only if "Use phone north" is on and it holds a `heading` with a bearing that arrived within `sensorStaleAfterMs`; it tells the wearer the result either way.
