import type {ReadonlyDeep} from 'type-fest';

import type {IEntry} from '$lib/dotnet-types';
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

/** The texts typed into senses and examples that `incoming` no longer has. */
export function textsTypedInRemovedParts(
  saved: ReadonlyDeep<IEntry>,
  edited: ReadonlyDeep<IEntry>,
  incoming: ReadonlyDeep<IEntry>,
): string[] {
  const kept = new Set(parts(incoming).map((part) => part.id));
  const removed = edited.senses.flatMap<{id: string}>((sense) =>
    kept.has(sense.id) ? sense.exampleSentences.filter((example) => !kept.has(example.id)) : [sense],
  );
  return removed.flatMap((part) => changedTexts(parts(saved).find((p) => p.id === part.id), part));
}

function parts(entry: ReadonlyDeep<IEntry>): {id: string}[] {
  return entry.senses.flatMap<{id: string}>((sense) => [sense, ...sense.exampleSentences]);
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
