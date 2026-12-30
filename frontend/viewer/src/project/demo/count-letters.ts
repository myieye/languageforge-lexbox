import type {IEntry, IWordLetters} from '$lib/dotnet-types';

/** What LetterCounter does in the backend */
export function countLetters(entries: Pick<IEntry, 'lexemeForm' | 'citationForm'>[]): IWordLetters[] {
  const byWs = new Map<string, {wordCount: number; letters: Map<string, number>}>();
  for (const {lexemeForm, citationForm} of entries) {
    for (const wsId of new Set([...Object.keys(lexemeForm), ...Object.keys(citationForm)])) {
      if (wsId.toLowerCase().includes('-zxxx-')) continue; // audio
      const word = `${lexemeForm[wsId] ?? ''} ${citationForm[wsId] ?? ''}`.toLowerCase().normalize('NFD');
      if (!word.trim()) continue;
      const inWord = new Set<string>();
      for (const [cluster] of word.matchAll(/[\p{L}\u2018\u2019]\p{M}*/gu)) {
        const [letter, ...marks] = cluster;
        inWord.add(letter);
        for (const mark of marks) inWord.add(letter + mark);
      }
      const counts = byWs.get(wsId) ?? {wordCount: 0, letters: new Map<string, number>()};
      byWs.set(wsId, counts);
      counts.wordCount++;
      for (const letter of inWord) counts.letters.set(letter, (counts.letters.get(letter) ?? 0) + 1);
    }
  }
  return [...byWs].map(([wsId, {wordCount, letters}]) => ({
    wsId,
    wordCount,
    letters: [...letters].map(([letter, count]) => ({letter, wordCount: count})),
  }));
}
