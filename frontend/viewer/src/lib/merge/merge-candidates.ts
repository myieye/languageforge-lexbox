import type {IEntry} from '$lib/dotnet-types';
import {
  classifyDuplicateCheckResults,
  getDuplicateCheckQueries,
  mergeSearchResults,
  type DuplicateCheckQueries,
  type DuplicateCheckWritingSystems,
} from '$lib/entry-editor/duplicate-check/duplicate-check';
import {isAlmostSameText} from './merge-plan';

/** Strongest first. Only a suggestion: homographs are often different words. */
export type MergeCandidateKind = 'same-word' | 'spelling' | 'similar-word' | 'same-meaning';

export interface MergeCandidate {
  entry: IEntry;
  kind: MergeCandidateKind;
}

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
  const forms = (of: IEntry) => writingSystems.vernacularNoAudio.flatMap(({wsId}) => [writingSystems.headword(of, wsId), of.lexemeForm[wsId] ?? '']).filter(form => form);
  const own = forms(entry);
  return classifyDuplicateCheckResults(others, queries, writingSystems)
    .map((match): MergeCandidate => {
      if (match.kind === 'similar-meaning') return {entry: match.entry, kind: 'same-meaning'};
      if (match.kind === 'similar-word' && forms(match.entry).some(form => own.some(text => isAlmostSameText(form, text)))) return {entry: match.entry, kind: 'spelling'};
      return {entry: match.entry, kind: match.kind};
    })
    .sort((a, b) => order.indexOf(a.kind) - order.indexOf(b.kind));
}
