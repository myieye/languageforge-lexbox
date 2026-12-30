/** How much of each locale is translated, from 0 to 1. */
export type TranslatedShares = Record<string, number>;

/** How much must be translated before the app starts in a language without being asked. */
const enoughToStart = 0.9;
/** An app that already started in a language stays in it, unless a release adds this many untranslated texts. */
const enoughToStay = 0.5;

/**
 * The first of the device's languages that the app can start in. Regions don't matter (fr-CA starts in fr), but the
 * script does: someone who reads Malay in Arabic script (ms-Arab) isn't given it in Latin script.
 */
export function pickDeviceLocale(deviceLanguages: readonly string[], translated: TranslatedShares, startedBefore?: string): string {
  const available = ['en', ...Object.keys(translated).filter((locale) => (
    translated[locale] >= (locale === startedBefore ? enoughToStay : enoughToStart)
  ))];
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
