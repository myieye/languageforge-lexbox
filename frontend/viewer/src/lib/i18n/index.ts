import {createSubscriber} from 'svelte/reactivity';
import {DotnetService} from '$lib/dotnet-types';
import {locale} from 'svelte-i18n-lingui';
import {locales} from './locales';
import {pickDeviceLocale, type TranslatedShares} from './device-locale';
import {tryUseService} from '$lib/services/service-provider';

const chosenKey = 'locale';
const startedKey = 'locale-started';
const hostTimeout = 2000;

const subscriber = createSubscriber(update => {
  return locale.subscribe(update);
});

/** Starts in the language the user chose, or else in the device's, if `translated` says enough of it is translated. */
export async function startLanguage(translated: TranslatedShares): Promise<void> {
  await loadLanguage(knownLocale(getLocal(chosenKey)) ?? await getStartLanguage(translated));
}

/** Switches to the language the user chose, and remembers it. */
export async function setLanguage(lang: string): Promise<void> {
  await loadLanguage(lang);
  try {
    localStorage.setItem(chosenKey, lang);
  } catch (error) {
    console.error('Failed to keep the chosen language in this browser', error);
  }
  await setPreference(chosenKey, lang);
}

/** Switches to a language without remembering it. */
export async function loadLanguage(lang: string): Promise<void> {
  // eslint-disable-next-line @typescript-eslint/no-unsafe-assignment
  const {messages} = await import(`../../locales/${lang}.po?lingui`);
  locale.set(lang, messages);
  document.documentElement.lang = lang;
}

async function getStartLanguage(translated: TranslatedShares): Promise<string> {
  const [chosen, startedBefore = 'en'] = await Promise.all([getPreference(chosenKey), getPreference(startedKey)]);
  const chosenLocale = knownLocale(chosen);
  if (chosenLocale) return chosenLocale;

  // WebView2 can say en-US whatever Windows' display language is, so there the host tells us
  const hostLanguage = tryUseService(DotnetService.FwLiteConfig)?.uiLanguage;
  const deviceLanguages = [...(hostLanguage ? [hostLanguage] : []), ...navigator.languages];
  const picked = pickDeviceLocale(deviceLanguages, translated, startedBefore);
  if (picked !== startedBefore) void setPreference(startedKey, picked);
  return picked;
}

function knownLocale(lang: string | undefined): string | undefined {
  return lang && Object.hasOwn(locales, lang) ? lang : undefined;
}

function getLocal(key: string): string | undefined {
  try {
    return localStorage.getItem(key) ?? undefined;
  } catch {
    return undefined; // the browser blocks storage
  }
}

/**
 * The host's copy, because FwLiteWeb gets a new port, and so an empty localStorage, each time it starts.
 * The app must still start if the host fails or doesn't answer.
 */
async function getPreference(key: string): Promise<string | undefined> {
  let timer: ReturnType<typeof setTimeout> | undefined;
  try {
    return await Promise.race([
      tryUseService(DotnetService.PreferencesService)?.get(key),
      new Promise<never>((_, reject) => {
        timer = setTimeout(() => reject(new Error('The host did not answer')), hostTimeout);
      }),
    ]);
  } catch (error) {
    console.error(`Failed to read ${key}`, error);
    return undefined;
  } finally {
    clearTimeout(timer);
  }
}

async function setPreference(key: string, value: string): Promise<void> {
  try {
    await tryUseService(DotnetService.PreferencesService)?.set(key, value);
  } catch (error) {
    console.error(`Failed to save ${key}`, error);
  }
}

export function subscribeLanguageChange() {
  subscriber();
}
