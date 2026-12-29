import type {IEntry, IRichString, ISense} from '$lib/dotnet-types';
import {isAudioWs} from '$lib/utils/media-filename';
import {defaultEntry, randomId} from '$lib/utils';
import type {WritingSystemService} from '$project/data';
import {AFFIXES} from '$project/data/morph-type-groups';
import {customFieldId, type CustomFieldId} from '$lib/views/custom-fields';
import {asString} from '$project/data/writing-system-service.svelte';
import type {ReadonlyDeep} from 'type-fest';
import {normalizeForExactCompare} from './duplicate-check';

/** Something that was typed for a new word and doesn't come along when only its meaning is added to an existing one */
export type LeftOut =
  | {field: 'lexemeForm' | 'citationForm' | 'literalMeaning' | 'note', wsId: string, text: string}
  | {field: 'customField', fieldId: CustomFieldId, wsId: string, text: string}
  | {field: 'morphType'}
  | {field: 'publishIn', publicationIds: string[]};

type Texts = ReadonlyDeep<Record<string, string | IRichString>>;

/** What the existing word has already isn't mentioned */
export function leftOut(
  typed: ReadonlyDeep<IEntry>,
  existing: ReadonlyDeep<IEntry>,
  writingSystems: Pick<WritingSystemService, 'headword'>,
  mainPublicationId?: string,
): LeftOut[] {
  const result: LeftOut[] = [];
  for (const field of ['lexemeForm', 'citationForm', 'literalMeaning', 'note'] as const) {
    for (const [wsId, value] of Object.entries(typed[field] as Texts)) {
      const text = normalizeForExactCompare(asString(value));
      if (!text) continue;
      const known = [asString(existing[field][wsId])];
      if ((field === 'lexemeForm' || field === 'citationForm') && !isAudioWs(wsId)) {
        known.push(existing.lexemeForm[wsId], existing.citationForm[wsId], writingSystems.headword(existing, wsId));
      }
      if (!known.some(other => normalizeForExactCompare(other) === text)) result.push({field, wsId, text: asString(value)!.trim()});
    }
  }
  for (const [id, texts] of Object.entries(typed.customFields?.texts ?? {})) {
    for (const [wsId, value] of Object.entries(texts as Texts)) {
      const text = normalizeForExactCompare(asString(value));
      if (!text || normalizeForExactCompare(asString(existing.customFields?.texts[id]?.[wsId])) === text) continue;
      result.push({field: 'customField', fieldId: customFieldId(id), wsId, text: asString(value)!.trim()});
    }
  }
  // Every new word is a stem at first, so that alone says little
  const isTelling = typed.morphType !== defaultEntry().morphType || AFFIXES.includes(existing.morphType);
  if (typed.morphType !== existing.morphType && isTelling) result.push({field: 'morphType'});
  // Every new word gets the main publication by itself
  const publicationIds = typed.publishIn.map(({id}) => id)
    .filter(id => id !== mainPublicationId && !existing.publishIn.some(other => other.id === id));
  if (publicationIds.length) result.push({field: 'publishIn', publicationIds});
  return result;
}

/** A typed gloss that one of the meanings has already, but for spaces around it */
export function knownGloss(typed: Pick<ISense, 'gloss'> | undefined, senses: ReadonlyDeep<ISense[]>): string | undefined {
  return Object.entries(typed?.gloss ?? {}).find(([wsId, gloss]) => {
    const text = normalizeForExactCompare(gloss);
    return text && !isAudioWs(wsId) && senses.some(sense => normalizeForExactCompare(sense.gloss[wsId]) === text);
  })?.[1].trim();
}

/** The same meaning for another word. With new ids, because a failed try may have used them. */
export function senseForEntry(sense: ISense, entryId: string): ISense {
  const id = randomId();
  return {
    ...sense, id, entryId,
    exampleSentences: sense.exampleSentences.map(example => ({...example, id: randomId(), senseId: id})),
  };
}
