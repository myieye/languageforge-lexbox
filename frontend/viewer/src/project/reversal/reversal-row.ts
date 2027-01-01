import type {IReversalIndexRow} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IReversalIndexRow';
import type {IReversalWord} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IReversalWord';
import {findTextMatches, type TextMatchOptions} from '$lib/utils/text-match';

const WORDS_SHOWN = 5;

/** One item per entry, with all its linked senses, so no word is listed twice */
export function groupWords(words: IReversalWord[]): {entryId: string, senses: IReversalWord[]}[] {
  const groups: {entryId: string, senses: IReversalWord[]}[] = [];
  for (const word of words) {
    const group = groups.find(g => g.entryId === word.entryId);
    if (group) group.senses.push(word);
    else groups.push({entryId: word.entryId, senses: [word]});
  }
  return groups;
}

/** Splits a long list, but never hides just one, whose place a button would take */
export function firstWords<T>(words: T[], showAll: boolean): {shown: T[], hiddenCount: number} {
  const shown = showAll || words.length <= WORDS_SHOWN + 1 ? words : words.slice(0, WORDS_SHOWN);
  return {shown, hiddenCount: words.length - shown.length};
}

function matches(row: IReversalIndexRow, search: string, options: TextMatchOptions): boolean {
  return !!row.text && findTextMatches(row.text, search, options).length > 0;
}

function anyMatches(row: IReversalIndexRow, search: string, options: TextMatchOptions): boolean {
  return matches(row, search, options) || row.subentries.some(subentry => anyMatches(subentry, search, options));
}

/** While searching, an entry that is only there for its subentries shows just those that match */
export function subentriesToShow(row: IReversalIndexRow, search: string, options: TextMatchOptions): IReversalIndexRow[] {
  const query = search.trim();
  if (!query || matches(row, query, options)) return row.subentries;
  const matching = row.subentries.filter(subentry => anyMatches(subentry, query, options));
  // none: this text matching is only close to the backend's, or an entry above matched
  return matching.length ? matching : row.subentries;
}
