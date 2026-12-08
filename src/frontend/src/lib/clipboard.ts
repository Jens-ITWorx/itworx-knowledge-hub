/**
 * Copies text to the clipboard, including on origins where the async Clipboard API does
 * not exist.
 *
 * `navigator.clipboard` is a secure-context-only API, exactly like `crypto.randomUUID`
 * (see lib/uuid.ts). This application is served over plain HTTP on a LAN address, so on
 * the live deployment `navigator.clipboard` is `undefined` and every "kopieer naar
 * klembord" affordance either threw or failed silently — including the one-time service
 * account token and the account recovery code in Beheer, which are shown once and
 * cannot be retrieved afterwards.
 *
 * The fallback is the pre-Clipboard-API `document.execCommand("copy")` path, which is
 * deprecated but still implemented by every current browser and, crucially, is *not*
 * gated on a secure context. Returns whether the text actually reached the clipboard so
 * callers can report an honest failure instead of a false "gekopieerd" confirmation.
 */
export async function copyText(value: string): Promise<boolean> {
  if (navigator.clipboard?.writeText) {
    try {
      await navigator.clipboard.writeText(value);
      return true;
    } catch {
      // Permission denied or a non-focused document — fall through to the legacy path
      // rather than giving up while a working alternative exists.
    }
  }

  const carrier = document.createElement("textarea");
  carrier.value = value;
  // Kept in the layout (not display:none) because execCommand only copies from an
  // element the browser considers selectable, but visually and audibly out of the way.
  carrier.setAttribute("readonly", "");
  carrier.setAttribute("aria-hidden", "true");
  carrier.style.cssText = "position:fixed;top:0;left:0;width:1px;height:1px;opacity:0;pointer-events:none;";
  document.body.appendChild(carrier);

  try {
    carrier.select();
    carrier.setSelectionRange(0, value.length);
    return document.execCommand("copy");
  } catch {
    return false;
  } finally {
    carrier.remove();
  }
}
