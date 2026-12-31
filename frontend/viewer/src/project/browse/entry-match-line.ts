// Finds the field value that explains why an entry is among the search results, for a row that doesn't show the match itself.
import type {IEntry} from '$lib/dotnet-types';
import {isAudioWs} from '$lib/activity/change-summary';
import {customTexts, type CustomField, type WithCustomFields} from '$lib/views/custom-fields';
import type {EntityType} from '$lib/views/entity-config';
import {findTextMatches, type TextMatchOptions} from '$lib/utils/text-match';
import {asString} from '$project/data/writing-system-service.svelte';

export type MatchField = 'lexemeForm' | 'citationForm' | 'gloss' | 'definition' | 'example' | 'translation' | 'note' | 'customField';

export interface EntryMatchLine {
  field: MatchField;
  /** Only for a custom field: its own name */
  customFieldLabel?: string;
  wsId: string;
  /** The value, or a window around its first match when it is long. */
  text: string;
}

export interface EntryMatchOptions extends TextMatchOptions {
  /** The search text. */
  query: string;
  /** Non-audio writing systems, in project order. */
  vernacular: readonly string[];
  analysis: readonly string[];
  /** The lexeme form with its morph markers. A search matches those only where there is no citation form. */
  displayLexemeForm?: (wsId: string) => string | undefined;
  /** The project's custom fields, in the order to look in them. */
  customFields?: readonly Pick<CustomField, 'fieldId' | 'entity' | 'label'>[];
}

type WsIds = (value: Record<string, unknown> | undefined) => readonly string[];

const MAX_LENGTH = 80;
// Short enough that the match lands inside the two lines the row shows, after the label, on a narrow list.
const LEAD = 24;

/**
 * The first match in the fields every search covers (word, then glosses). Without one, the first match in sense order:
 * per sense its definition, then its examples, each followed by its translations. The word's note and its custom fields come last.
 */
export function findEntryMatchLine(entry: IEntry, options: EntryMatchOptions): EntryMatchLine | undefined {
  const query = options.query.trim();
  if (!query) return undefined;
  const {vernacular, analysis, displayLexemeForm} = options;

  function searchedLexemeForm(ws: string): string | undefined {
    return entry.citationForm[ws]?.trim() || !displayLexemeForm ? entry.lexemeForm[ws] : displayLexemeForm(ws);
  }

  function* candidates(vernacular: WsIds, analysis: WsIds): Generator<[MatchField, string, string | undefined]> {
    for (const ws of vernacular(entry.lexemeForm)) yield ['lexemeForm', ws, searchedLexemeForm(ws)];
    for (const ws of vernacular(entry.citationForm)) yield ['citationForm', ws, entry.citationForm[ws]];
    for (const sense of entry.senses) {
      for (const ws of analysis(sense.gloss)) yield ['gloss', ws, sense.gloss[ws]];
    }
    for (const sense of entry.senses) {
      for (const ws of analysis(sense.definition)) yield ['definition', ws, asString(sense.definition?.[ws])];
      for (const example of sense.exampleSentences) {
        for (const ws of vernacular(example.sentence)) yield ['example', ws, asString(example.sentence?.[ws])];
        for (const translation of example.translations) {
          for (const ws of analysis(translation.text)) yield ['translation', ws, asString(translation.text?.[ws])];
        }
      }
    }
    for (const ws of analysis(entry.note)) yield ['note', ws, asString(entry.note?.[ws])];
  }
  // FieldWorks projects also search writing systems they no longer use
  function unlisted(listed: readonly string[]): WsIds {
    return value => Object.keys(value ?? {}).filter(ws => !listed.includes(ws) && !isAudioWs(ws));
  }

  for (const [field, wsId, text] of [
    ...candidates(() => vernacular, () => analysis),
    ...candidates(unlisted(vernacular), unlisted(analysis)),
  ]) {
    if (!text) continue;
    const match = findTextMatches(text, query, options)[0];
    if (match) return {field, wsId, text: snippetAround(text, match.start, match.end)};
  }
  const examples = entry.senses.flatMap(sense => sense.exampleSentences);
  const objects: Record<EntityType, WithCustomFields[]> = {entry: [entry], sense: entry.senses, example: examples};
  for (const {fieldId, entity, label} of options.customFields ?? []) {
    for (const [wsId, value] of objects[entity].flatMap(object => Object.entries(customTexts(object, fieldId) ?? {}))) {
      const text = isAudioWs(wsId) ? undefined : asString(value);
      const match = text && findTextMatches(text, query, options)[0];
      if (match) return {field: 'customField', customFieldLabel: label, wsId, text: snippetAround(text, match.start, match.end)};
    }
  }
  return undefined;
}

/** The whole text when short; otherwise a window that starts a few words before the match. Cuts at spaces where it can. */
export function snippetAround(text: string, matchStart: number, matchEnd: number): string {
  if (text.length <= MAX_LENGTH) return text;
  let start = Math.max(0, matchStart - LEAD);
  if (start > 0) {
    const space = text.indexOf(' ', start);
    start = space >= 0 && space < matchStart ? space + 1 : avoidSplit(text, start);
  }
  let end = Math.min(text.length, Math.max(start + MAX_LENGTH, matchEnd));
  if (end < text.length) {
    const space = text.lastIndexOf(' ', end);
    end = space > matchEnd ? space : avoidSplit(text, end);
  }
  return (start > 0 ? '...' : '') + text.slice(start, end) + (end < text.length ? '...' : '');
}

// Don't cut between a base character and its combining marks, or inside a surrogate pair.
function avoidSplit(text: string, index: number): number {
  while (index < text.length && /[\p{M}\uDC00-\uDFFF]/u.test(text.charAt(index))) index++;
  return index;
}
