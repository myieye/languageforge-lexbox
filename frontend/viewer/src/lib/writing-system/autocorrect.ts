import {WritingSystemType, type IWritingSystem} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';

/** Phonetic transcriptions (fonipa, fonxsamp...) and private codes (x-...) */
const specialCode = /(^|-)(fon[a-z]+|x)(-|$)/i;

/**
 * The `autocorrect` attribute for text in this writing system. A phone's keyboard silently replaces words
 * that aren't in its dictionary, which is most vernacular words.
 */
export function autocorrectFor(ws: ReadonlyDeep<Pick<IWritingSystem, 'wsId' | 'type'>>): 'off' | undefined {
  return ws.type === WritingSystemType.Vernacular || specialCode.test(ws.wsId) ? 'off' : undefined;
}
