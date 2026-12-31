import type {IEntry} from '$lib/dotnet-types';
import {asString} from '$project/data';
import {customFieldId, type WithCustomFields} from '$lib/views/custom-fields';
import type {ReadonlyDeep} from 'type-fest';
import {isRichString, same} from './merge-edit';
import {variantKey} from './variant-links';

export type ReplacedText = {
  /** The entry, sense or example that has it */
  subjectId: string;
  fieldId: string;
  /** Empty for a field that has only one text */
  wsId: string;
  own: string;
  /** Empty if it was cleared */
  text: string;
};

type Text = Pick<ReplacedText, 'subjectId' | 'fieldId' | 'wsId'> & {value: unknown; parts: string[]};

/**
 * The texts that somebody else wrote and an edit replaced or deleted. `replaced` is what the entry was right before.
 * The same rule as the backend's ReplacedValues, but only for texts. `isSingle` is for custom fields: a new text replaces the
 * only one there, in whatever language that is.
 */
export function replacedTexts(
  before: ReadonlyDeep<IEntry>, after: ReadonlyDeep<IEntry>, replaced: ReadonlyDeep<IEntry>, isSingle: (fieldId: string) => boolean = () => false,
): ReplacedText[] {
  const [old, edited, theirs] = [before, after, replaced].map((entry) => textsOf(entry, isSingle));
  return [...new Map([...theirs.texts, ...edited.texts, ...old.texts])].flatMap(([key, {subjectId, fieldId, wsId, parts}]) => {
    if (!theirs.parts.has(parts.at(-1)!)) return []; // it was deleted, so nothing was replaced
    const [from, to, text] = [old, edited, theirs].map(({texts}) => texts.get(key)?.value);
    const isDeleted = parts.some((part) => old.parts.has(part) && !edited.parts.has(part));
    if (same(from, to) && !isDeleted) return [];
    const [start, own, their] = [from, to, text].map(plainText);
    if (same(their, start) || same(their, own)) return [];
    return {subjectId, fieldId, wsId, own, text: their};
  });
}

function textsOf(entry: ReadonlyDeep<IEntry>, isSingle: (fieldId: string) => boolean): {texts: Map<string, Text>; parts: Set<string>} {
  const texts = new Map<string, Text>();
  const allParts = new Set<string>();

  function add(parts: string[], subjectId: string, fieldId: string, values: object | undefined) {
    parts.forEach((part) => allParts.add(part));
    for (const [wsId, value] of Object.entries(values ?? {})) {
      texts.set([parts.at(-1), fieldId, wsId].join(' '), {subjectId, fieldId, wsId, value, parts});
    }
  }
  function addCustom(parts: string[], subjectId: string, object: ReadonlyDeep<WithCustomFields>) {
    for (const [id, values] of Object.entries(object.customFields?.texts ?? {})) {
      const fieldId = customFieldId(id);
      add(parts, subjectId, fieldId, isSingle(fieldId) ? {'': Object.values(values)[0]} : values);
    }
  }

  const {id} = entry;
  add([id], id, 'lexemeForm', entry.lexemeForm);
  add([id], id, 'citationForm', entry.citationForm);
  add([id], id, 'literalMeaning', entry.literalMeaning);
  add([id], id, 'note', entry.note);
  addCustom([id], id, entry);
  for (const link of [...entry.variantOf ?? [], ...entry.variants ?? []]) add([id], id, `comment ${variantKey(link)}`, link.comment);
  for (const sense of entry.senses ?? []) {
    add([sense.id], sense.id, 'gloss', sense.gloss);
    add([sense.id], sense.id, 'definition', sense.definition);
    addCustom([sense.id], sense.id, sense);
    for (const picture of sense.pictures ?? []) add([sense.id, picture.id], sense.id, 'pictures', picture.caption);
    for (const example of sense.exampleSentences ?? []) {
      const parts = [sense.id, example.id];
      add(parts, example.id, 'sentence', example.sentence);
      add(parts, example.id, 'reference', {'': example.reference});
      addCustom(parts, example.id, example);
      for (const translation of example.translations ?? []) add([...parts, translation.id], example.id, 'translations', translation.text);
    }
  }
  return {texts, parts: allParts};
}

function plainText(value: unknown): string {
  return typeof value === 'string' ? value : isRichString(value) ? asString(value) ?? '' : '';
}
