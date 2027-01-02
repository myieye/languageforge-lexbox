import type {Plugin} from 'vite';
import {getFormat} from '@lingui/cli/api';
import {locales} from './src/lib/i18n/locales.ts';
import path from 'node:path';

type Catalog = Record<string, {translation?: string, obsolete?: boolean}>;

/** The share of the source texts that `catalog` translates. */
export function translatedShare(source: Catalog, catalog: Catalog): number {
  const ids = Object.keys(source).filter((id) => !source[id].obsolete);
  return ids.filter((id) => catalog[id]?.translation).length / ids.length;
}

/**
 * Provides `virtual:translated-locales`: how much of each locale is translated, counted from the .po files on every
 * build. So a language switches itself on (or off) with its translations; device-locale.ts has the limits.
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
        [locale, translatedShare(source, await read(locale))] as const
      )));
      this.info(shares.map(([locale, share]) => `${locale} ${Math.floor(share * 100)}%`).join(', '));
      return `export default ${JSON.stringify(Object.fromEntries(shares))};`;
    },
  };
}
