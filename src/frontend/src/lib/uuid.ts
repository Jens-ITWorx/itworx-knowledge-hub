/**
 * An RFC 4122 version-4 identifier that also works outside a secure context.
 *
 * `crypto.randomUUID()` is exposed **only on secure origins** (HTTPS, or localhost).
 * This application is routinely served over plain HTTP on a LAN address — the live
 * deployment answers on `http://192.0.2.10:1235` — where `window.isSecureContext`
 * is `false` and `crypto.randomUUID` is simply `undefined`. Every component that called
 * it directly therefore threw `TypeError: crypto.randomUUID is not a function` *during
 * render*, which the route error boundary caught and replaced with "Deze pagina kon niet
 * worden geladen". That is precisely what made the knowledge editor unreachable while
 * the read-only views kept working.
 *
 * The fallback is not a weaker substitute: `crypto.getRandomValues()` is available in
 * every context, secure or not, so the generated identifier stays cryptographically
 * random. Only the last resort — no Web Crypto at all, which no supported browser
 * presents — degrades to `Math.random()`, and it exists purely so this helper can never
 * itself become the thing that throws.
 */
export function newUuid(): string {
  const webCrypto: Crypto | undefined = globalThis.crypto;

  if (typeof webCrypto?.randomUUID === "function") {
    return webCrypto.randomUUID();
  }

  const bytes = new Uint8Array(16);
  if (typeof webCrypto?.getRandomValues === "function") {
    webCrypto.getRandomValues(bytes);
  } else {
    for (let index = 0; index < bytes.length; index += 1) {
      bytes[index] = Math.floor(Math.random() * 256);
    }
  }

  // Version 4 in the high nibble of byte 6, variant 10xx in the top bits of byte 8
  // (RFC 4122 §4.4) — without these the value would be random but not a valid v4 UUID,
  // and the API rejects malformed idempotency keys.
  bytes[6] = ((bytes[6] ?? 0) & 0x0f) | 0x40;
  bytes[8] = ((bytes[8] ?? 0) & 0x3f) | 0x80;

  const hex = Array.from(bytes, (byte) => byte.toString(16).padStart(2, "0")).join("");
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}
