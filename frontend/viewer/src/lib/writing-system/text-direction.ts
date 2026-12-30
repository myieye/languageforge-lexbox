import {WritingSystemType, type IWritingSystem} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';

export type TextDirection = 'rtl' | 'ltr' | 'auto';

/** Scripts that are written from right to left; Aran is the Nastaliq style of Arabic */
const rightToLeftScripts = new Set([
  'Adlm', 'Arab', 'Aran', 'Gara', 'Hebr', 'Mand', 'Mend', 'Nkoo', 'Rohg', 'Samr', 'Syrc', 'Syre', 'Syrj', 'Syrn', 'Thaa', 'Yezi',
  // Ancient ones
  'Armi', 'Avst', 'Chrs', 'Cprt', 'Elym', 'Hatr', 'Hung', 'Lydi', 'Mani', 'Merc', 'Mero', 'Narb', 'Nbat', 'Orkh', 'Ougr',
  'Palm', 'Phli', 'Phlp', 'Phnx', 'Prti', 'Sarb', 'Sidt', 'Sogd', 'Sogo',
]);

/** Phonetic transcriptions (fonipa, fonxsamp...) are in Latin letters, whatever the language */
const phonetic = /-fon[a-z]+(-|$)/i;

/**
 * The `dir` attribute for text in this writing system. FieldWorks stores the direction with the writing system,
 * but we don't sync that, so it is derived from the code.
 *
 * Where the script isn't certain, the browser decides by the first letter (`auto`). A known direction is better:
 * a field stays put while it is empty, and when its text starts with a word in another script.
 * To show a text whose writing system isn't known, use `dir="auto"` or `<bdi>`.
 */
export function directionFor(ws: ReadonlyDeep<Pick<IWritingSystem, 'wsId' | 'type'>> | undefined): TextDirection {
  if (!ws) return 'auto';
  if (phonetic.test(ws.wsId.split(/-x-/i)[0])) return 'ltr';
  let locale: Intl.Locale;
  try {
    locale = new Intl.Locale(ws.wsId);
  } catch {
    return 'auto'; // e.g. x-kal
  }
  if (locale.script) return directionOfScript(locale.script);
  if (/^und\b/i.test(ws.wsId)) return 'auto'; // would become English
  const direction = directionOfScript(locale.maximize().script);
  // A minority language can have another script than the one it is known for, without the code saying so
  return direction === 'ltr' && ws.type === WritingSystemType.Vernacular ? 'auto' : direction;
}

function directionOfScript(script: string | undefined): TextDirection {
  // Private scripts (Qaaa to Qabx) and the codes with Z (none, unknown, unwritten) say nothing
  if (!script || /^(Qa|Z)/.test(script)) return 'auto';
  return rightToLeftScripts.has(script) ? 'rtl' : 'ltr';
}
