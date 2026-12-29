import type {IEntry} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';

// Set by the app and not by a person, or a copy of something outside the word. getEntry gives a $type, getEntryWithReview doesn't.
const NOT_CONTENT = new Set(['order', 'homographNumber', 'headword', 'createdAt', 'updatedAt', 'deletedAt', 'complexForms', 'variants', 'partOfSpeech',
  'entryId', 'senseId', 'componentHeadword', 'complexFormHeadword', 'variantHeadword', 'mainHeadword', 'maybeId', '$type']);
const ONLY_THE_ID = new Set(['semanticDomains', 'publishIn', 'complexFormTypes', 'types']);

function content(value: unknown, key?: string): unknown {
  if (typeof value === 'string') return value.normalize('NFD') || undefined;
  if (Array.isArray(value)) {
    if (!value.length) return undefined;
    return key && ONLY_THE_ID.has(key) ? value.map((item: {id: string}) => item.id).sort() : value.map(item => content(item));
  }
  if (value && typeof value === 'object') {
    const fields = Object.entries(value).filter(([name]) => !NOT_CONTENT.has(name))
      .map(([name, field]) => [name, content(field, name)] as const).filter(([, field]) => field !== undefined)
      .sort(([a], [b]) => a < b ? -1 : 1);
    return fields.length ? Object.fromEntries(fields) : undefined;
  }
  return value ?? undefined;
}

/** What {@link sameContent} compares, for keeping a word as it was at some moment. */
export function contentOf(entry: ReadonlyDeep<IEntry>): string {
  return JSON.stringify(content(entry));
}

/** Whether somebody who saw one of them has seen the other. Differences that saving makes by itself don't count. */
export function sameContent(a: ReadonlyDeep<IEntry>, b: ReadonlyDeep<IEntry>): boolean {
  return contentOf(a) === contentOf(b);
}
