/**
 * The first of the device's languages that the app can start in. Regions don't matter (fr-CA starts in fr), but the
 * script does: someone who reads Malay in Arabic script (ms-Arab) isn't given it in Latin script.
 */
export function pickDeviceLocale(deviceLanguages: readonly string[], translatedLocales: readonly string[]): string {
  const available = ['en', ...translatedLocales];
  for (const language of deviceLanguages) {
    const locale = available.find((l) => languageAndScript(l) === languageAndScript(language));
    if (locale) return locale;
  }
  return 'en';
}

function languageAndScript(tag: string): string | undefined {
  try {
    // also replaces old codes, such as `in` for Indonesian
    const {language, script} = new Intl.Locale(tag).maximize();
    return `${language}-${script}`;
  } catch {
    return undefined; // not a language tag, such as `C` on some Linux systems
  }
}
