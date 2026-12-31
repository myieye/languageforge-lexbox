import {MorphTypeKind, type IEntry, type IRichString} from '$lib/dotnet-types';
import type {StoredWord} from './word-store';

type Texts = Record<string, string | IRichString | undefined>;

function textsOf(...fields: (object | undefined)[]): string[] {
  return fields.flatMap(field => Object.values((field ?? {}) as Texts))
    .map(text => typeof text === 'string' ? text : text?.spans.map(span => span.text).join('') ?? '')
    .filter(text => text.trim());
}

/** Whether a photo that was added on this page is still there without a word, and for the same meaning. */
export function waitsForWord({senseId, pictureId, gloss, glossLanguage}: StoredWord, {lexemeForm, citationForm, senses}: IEntry): boolean {
  return !textsOf(lexemeForm, citationForm).length
    && senses.some(sense => sense.id === senseId && sense.gloss[glossLanguage!] === gloss && sense.pictures.some(({id}) => id === pictureId));
}

/** Whether the dictionary has something in this word that wasn't added on this page, by somebody else or in the word itself. */
export function hasMoreThanAdded({word, marked, morphType, gloss, recording, photo, sent, saved, senseId, pictureId, topic}: StoredWord, entry: IEntry): boolean {
  const own = new Set([...sent ?? [], word, marked, saved?.word, gloss, saved?.gloss, recording?.mediaUri, saved?.recording].map(text => text?.normalize()));
  const isOwn = (text: string) => own.has(text.normalize());
  return !textsOf(entry.lexemeForm).every(isOwn)
    || ![MorphTypeKind.Stem, morphType].includes(entry.morphType)
    || textsOf(entry.citationForm, entry.literalMeaning, entry.note, ...Object.values(entry.customFields?.texts ?? {})).length > 0
    || [entry.components, entry.complexForms, entry.complexFormTypes, entry.variantOf, entry.variants].some(links => links?.length)
    || entry.senses.some(sense => sense.id !== senseId
      || !textsOf(sense.gloss).every(isOwn)
      || textsOf(sense.definition, ...Object.values(sense.customFields?.texts ?? {})).length > 0
      || !!sense.partOfSpeechId
      || sense.exampleSentences.length > 0
      || sense.semanticDomains.some(({id}) => id !== topic?.id)
      || sense.pictures.some(({id, mediaUri, caption}) => id !== pictureId || ![photo?.mediaUri, saved?.photo].includes(mediaUri) || textsOf(caption).length > 0));
}
