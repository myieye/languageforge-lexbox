import type {IRichString} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IRichString';
import {asString} from '$project/data';

const NOT_TYPED_TEXT =
  /^(id|partOfSpeech|semanticDomains|publishIn|complexFormTypes|components|complexForms|pictures)$|Id$|At$/;

/** The texts in `after` that `before` doesn't have in the same place. Senses, examples etc. are matched by id. */
export function changedTexts(before: unknown, after: unknown): string[] {
  if (isRichString(after)) return changedTexts(isRichString(before) ? asString(before) : undefined, asString(after));
  if (typeof after === 'string') return after && after !== before ? [after] : [];
  if (!after || typeof after !== 'object') return [];
  return Object.entries(after)
    .filter(([key]) => !NOT_TYPED_TEXT.test(key))
    .flatMap(([key, value]) => changedTexts(counterpart(before, key, value), value));
}

/** Those of the texts that are nowhere in `value`. */
export function missingTexts(value: unknown, texts: string[]): string[] {
  // The backend stores text decomposed
  const present = new Set(changedTexts(undefined, value).map((text) => text.normalize()));
  return texts.filter((text) => !present.has(text.normalize()));
}

function counterpart(before: unknown, key: string, value: unknown): unknown {
  if (!before || typeof before !== 'object') return undefined;
  if (Array.isArray(before) && hasId(value)) return before.find((item) => hasId(item) && item.id === value.id);
  return (before as Record<string, unknown>)[key];
}

function hasId(value: unknown): value is {id: unknown} {
  return !!value && typeof value === 'object' && 'id' in value;
}

function isRichString(value: unknown): value is IRichString {
  return !!value && typeof value === 'object' && 'spans' in value;
}
