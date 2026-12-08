/** Safely reads a text field from a native `FormData` snapshot — `FormData.get`
 * returns `string | File | null`, and blind `String(...)` on that union risks the
 * default `"[object File]"` stringification if a same-named file input ever exists;
 * this narrows to the string case explicitly instead. */
export function textValue(formData: FormData, key: string): string {
  const value = formData.get(key);
  return typeof value === "string" ? value : "";
}
