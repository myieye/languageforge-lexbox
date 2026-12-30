import type {INewProjectLanguage} from '$lib/dotnet-types';
import {locales} from '$lib/i18n/locales';

export type ChosenLanguage = INewProjectLanguage & {name: string, country?: string, moreCountries?: number};

/** Longer parts aren't valid in a language code */
const MAX_PART_LENGTH = 8;

/** These mean something else in a language code, and FieldWorks can't open a language with one of them as its name */
const RESERVED_PARTS = ['x', 'audio', 'emic', 'etic'];

/** A private code (BCP 47) for a language that has no code of its own */
export function unlistedLanguageCode(name: string): string {
  const letters = name.normalize('NFD').toLowerCase().replace(/[^a-z0-9]/g, '').slice(0, MAX_PART_LENGTH);
  return letters && !RESERVED_PARTS.includes(letters) ? `qaa-x-${letters}` : 'qaa';
}

/** The languages of the app itself, which people who use it can probably explain words in */
export function appLanguages(): ChosenLanguage[] {
  return Object.entries(locales).map(([code, name]) => ({code, name}));
}

export function appLanguage(locale: string): ChosenLanguage | undefined {
  return appLanguages().find(language => language.code === locale);
}
