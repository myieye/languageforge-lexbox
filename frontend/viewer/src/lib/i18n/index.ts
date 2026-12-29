import {createSubscriber} from 'svelte/reactivity';
import {DotnetService} from '$lib/dotnet-types';
import {locale} from 'svelte-i18n-lingui';
import {locales} from './locales';
import {pickDeviceLocale} from './device-locale';
import {tryUseService} from '$lib/services/service-provider';

const storageKey = 'locale';
const subscriber = createSubscriber(update => {
  return locale.subscribe(update);
});

/** Starts in the language the user chose, or else in the device's language if that is one of `translatedLocales`. */
export async function startLanguage(translatedLocales: readonly string[]): Promise<void> {
  await loadLanguage(await getChosenLanguage() ?? pickDeviceLocale(navigator.languages, translatedLocales));
}

/** Switches to the language the user chose, and remembers it. */
export async function setLanguage(lang: string): Promise<void> {
  await loadLanguage(lang);
  localStorage.setItem(storageKey, lang);
  await tryUseService(DotnetService.PreferencesService)?.set(storageKey, lang);
}

async function loadLanguage(lang: string): Promise<void> {
  // eslint-disable-next-line @typescript-eslint/no-unsafe-assignment
  const {messages} = await import(`../../locales/${lang}.po?lingui`);
  locale.set(lang, messages);
  document.documentElement.lang = lang;
}

async function getChosenLanguage(): Promise<string | undefined> {
  const chosen = localStorage.getItem(storageKey) ?? await getPreference();
  return chosen && Object.hasOwn(locales, chosen) ? chosen : undefined;
}

/** FwLiteWeb gets a new port, and so an empty localStorage, each time it starts. */
async function getPreference(): Promise<string | undefined> {
  try {
    return await tryUseService(DotnetService.PreferencesService)?.get(storageKey);
  } catch (error) {
    console.error('Failed to read the chosen language', error);
    return undefined; // the app must still start
  }
}

export function subscribeLanguageChange() {
  subscriber();
}
