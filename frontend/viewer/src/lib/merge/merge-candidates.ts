import type {IEntry} from '$lib/dotnet-types';
import {
  classifyDuplicateCheckResults,
  getDuplicateCheckQueries,
  mergeSearchResults,
  type DuplicateCheckMatchKind,
  type DuplicateCheckQueries,
  type DuplicateCheckWritingSystems,
} from '$lib/entry-editor/duplicate-check/duplicate-check';
import {comparable, matchWords, type WordMatchKind} from './word-match';

/** Strongest first. Only a suggestion: homographs are often different words. */
export type MergeCandidateKind = 'same-word' | 'spelling' | 'similar-word' | 'same-meaning';

export interface MergeCandidate {
  entry: IEntry;
  kind: MergeCandidateKind;
}

// The same rules as in the list of possible duplicates, so that both say the same about two words
const fromWordMatch: Record<WordMatchKind, MergeCandidateKind> = {'same-word': 'same-word', 'spelling': 'spelling', 'similar': 'similar-word'};
const fromDuplicateCheck: Record<DuplicateCheckMatchKind, MergeCandidateKind> = {'same-word': 'same-word', 'similar-word': 'similar-word', 'similar-meaning': 'same-meaning'};

const order: MergeCandidateKind[] = ['same-word', 'spelling', 'similar-word', 'same-meaning'];

/** Every meaning can have the duplicate, so all glosses are looked for, but not the same one twice */
export function getMergeQueries(entry: IEntry, writingSystems: DuplicateCheckWritingSystems): DuplicateCheckQueries {
  const vernacular = getDuplicateCheckQueries(entry, undefined, writingSystems).vernacular;
  const analysis = entry.senses.flatMap(sense => getDuplicateCheckQueries({lexemeForm: {}, citationForm: {}}, sense, writingSystems).analysis);
  return {vernacular, analysis: analysis.filter((query, i) => analysis.findIndex(({bare}) => bare === query.bare) === i)};
}

export function rankMergeCandidates(
  entry: IEntry, results: IEntry[][], queries: DuplicateCheckQueries, writingSystems: DuplicateCheckWritingSystems,
): MergeCandidate[] {
  const others = mergeSearchResults(results).filter(other => other.id !== entry.id);
  // Two words can have the same lexeme form under different citation forms
  const comparables = (word: IEntry) => [word, {...word, citationForm: {}}].map(version => comparable(version, writingSystems));
  const own = comparables(entry);
  const matches = (other: IEntry) => comparables(other).flatMap(theirs => own.flatMap(ours => matchWords(ours, theirs) ?? [])).map(kind => fromWordMatch[kind]);
  const found = new Map(classifyDuplicateCheckResults(others, queries, writingSystems).map(match => [match.entry.id, fromDuplicateCheck[match.kind]]));
  return others
    .flatMap((entry): MergeCandidate[] => {
      // Here the user looks for one word, so anything that is a bit like it is shown too
      const kinds = [...matches(entry), found.get(entry.id)];
      const kind = order.find(kind => kinds.includes(kind));
      return kind ? [{entry, kind}] : [];
    })
    .sort((a, b) => order.indexOf(a.kind) - order.indexOf(b.kind));
}
