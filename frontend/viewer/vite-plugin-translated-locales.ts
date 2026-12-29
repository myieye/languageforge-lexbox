import type {Plugin} from 'vite';
import {getFormat} from '@lingui/cli/api';
import {locales} from './src/lib/i18n/locales.ts';
import path from 'node:path';

/** How much of a language must be translated before the app starts in it without being asked. */
export const minTranslated = 0.9;

type Catalog = Record<string, {translation?: string, obsolete?: boolean}>;

/** The share of the source texts that `catalog` translates. */
export function translatedShare(source: Catalog, catalog: Catalog): number {
  const ids = Object.keys(source).filter((id) => !source[id].obsolete);
  return ids.filter((id) => catalog[id]?.translation).length / ids.length;
}

/**
 * Provides `virtual:translated-locales`: the locales that are translated well enough to start in, counted from
 * the .po files on every build. So a language switches itself on (or off) with its translations.
 */
export function translatedLocales(): Plugin {
  const name = 'virtual:translated-locales';
  const resolvedName = '\0' + name;
  return {
    name: 'translated-locales',
    resolveId: (id) => (id === name ? resolvedName : undefined),
    async load(id) {
      if (id !== resolvedName) return;
      const format = await getFormat('po', {}, 'en');
      const read = async (locale: string): Promise<Catalog> => {
        const file = path.resolve(import.meta.dirname, `src/locales/${locale}.po`);
        this.addWatchFile(file);
        return await format.read(file, locale) ?? {};
      };
      const source = await read('en');
      const shares = await Promise.all(Object.keys(locales).map(async (locale) => (
        {locale, share: translatedShare(source, await read(locale))}
      )));
      this.info(`needs ${minTranslated * 100}%: ` + shares.map(({locale, share}) => `${locale} ${Math.floor(share * 100)}%`).join(', '));
      return `export default ${JSON.stringify(shares.filter(({share}) => share >= minTranslated).map(({locale}) => locale))};`;
    },
  };
}
