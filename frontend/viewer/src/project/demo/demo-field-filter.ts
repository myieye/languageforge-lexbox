import type {IEntry, IMultiString, IRichMultiString} from '$lib/dotnet-types';
import type {IRichString} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IRichString';
import {findTextMatches} from '$lib/utils/text-match';

type Texts = IMultiString | IRichMultiString | undefined;

// One item for each object that has the field, like the backend's EntryFilterMapProvider
const FIELDS: Record<string, (entry: IEntry, id: string) => Texts[][]> = {
  'lexemeForm': entry => [[entry.lexemeForm]],
  'citationForm': entry => [[entry.citationForm]],
  'note': entry => [[entry.note]],
  'senses.gloss': entry => entry.senses.map(sense => [sense.gloss]),
  'senses.definition': entry => entry.senses.map(sense => [sense.definition]),
  'senses.exampleSentences.sentence': entry => examples(entry).map(example => [example.sentence]),
  'senses.exampleSentences.translations.text': entry => examples(entry).map(example => example.translations.map(({text}) => text)),
  // eslint-disable-next-line @typescript-eslint/naming-convention -- a path of the filter
  CustomFields: (entry, id) => [[entry.customFields?.texts[id]]],
  'Senses.CustomFields': (entry, id) => entry.senses.map(sense => [sense.customFields?.texts[id]]),
  'Senses.ExampleSentences.CustomFields': (entry, id) => examples(entry).map(example => [example.customFields?.texts[id]]),
};

function examples(entry: IEntry) {
  return entry.senses.flatMap(sense => sense.exampleSentences);
}

/** Splits at commas that aren't part of a value */
export function splitClauses(gridifyFilter: string): string[] {
  return gridifyFilter.split(/(?<!(?<!\\)(?:\\\\)*\\),/).map(clause => clause.trim());
}

/** The clauses fieldFilterClause(), emptyFilterClause() and customFieldClause() emit. Undefined for any other. */
export function demoFieldFilter(clause: string): ((entry: IEntry) => boolean) | undefined {
  const alternatives = (clause.startsWith('(') ? clause.slice(1, -1) : clause).split(/(?<!(?<!\\)(?:\\\\)*\\)\|/).map(comparison);
  if (alternatives.some(matches => !matches)) return undefined;
  return entry => alternatives.some(matches => matches!(entry));
}

function comparison(clause: string): ((entry: IEntry) => boolean) | undefined {
  const [, path, brackets, op, escaped] = /^([\w.]+)\[([^\]]+)\](=|!=|#=|#d?i[*^$])(.*)$/s.exec(clause) ?? [];
  const field = FIELDS[path];
  if (!field) return undefined;
  const value = escaped.replace(/\\(.)/gs, '$1');
  const wsIds = path.endsWith('CustomFields') ? undefined : brackets.split(' ');
  return entry => field(entry, brackets).some((ofObject) => {
    const texts = ofObject.flatMap(text => plainTexts(text, wsIds));
    if (op === '#=') return texts.includes(value);
    if (op === '=') return value ? texts.includes(value) : !texts.length;
    if (op === '!=') return value ? !texts.includes(value) : !!texts.length;
    return texts.some(text => findTextMatches(text, value, {matchDiacritics: !op.includes('d')})
      .some(({start, end}) => op.endsWith('*') || (op.endsWith('^') ? start === 0 : end === text.length)));
  });
}

function plainTexts(texts: Texts, wsIds: string[] | undefined): string[] {
  return Object.entries(texts ?? {})
    .filter(([ws]) => !wsIds || wsIds.includes(ws))
    .map(([, text]) => typeof text === 'string' ? text : (text as IRichString).spans.map(span => span.text).join(''))
    .filter(text => text);
}
