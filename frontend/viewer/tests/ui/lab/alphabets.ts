const span = (from: number, to: number) => Array.from({length: to - from + 1}, (_, i) => String.fromCodePoint(from + i)).filter(c => /\p{L}/u.test(c));
export const alphabets: Record<string, string[]> = {
  latin27: ['', ...'abcdefghijklmnopqrstuvwxyz'],
  latin43: ['', ...'a á b ɓ c ch d ɗ dh e ɛ f g gb gh h i j k kh kp l m n ng ngb ng\' ny o ɔ p r s sh t th u v w x y z zh'.split(' ')].slice(0, 43),
  thai: ['', ...span(0x0e01, 0x0e2e), 'ฯ', 'ๆ'],
  devanagari: ['', ...span(0x0905, 0x0914).filter(c => !'ऌऍऎऑऒ'.includes(c)), ...span(0x0915, 0x0939)],
  arabic: 'ا ب ت ث ج ح خ د ذ ر ز س ش ص ض ط ظ ع غ ف ق ك ل م ن ه و ي'.split(' '),
  ethiopic: span(0x1200, 0x1357).filter((_, i) => i % 7 !== 6 || i < 100).slice(0, 239),
  chinese: span(0x4e00, 0x9fa0).filter((_, i) => i % 11 === 0).slice(0, 1800),
  private: ['a', 'b', '\u{f25a}', '\u{1e903}', '𞤀', 'z'],
};
export type Setup = {letters: string[], perLetter: number, finder: string, place?: string};
/** Runs in the page: replaces the demo's words by ones for the given letters, in that order. */
export function useWords({letters, perLetter}: {letters: string[], perLetter: number}) {
  const api = window.__PLAYWRIGHT_UTILS__.demoApi as any;
  const template = {...api._entries[0]};
  const words: any[] = [];
  letters.forEach((letter, l) => {
    const count = Math.max(1, Math.round(perLetter * (0.4 + ((l * 7) % 10) / 8)));
    for (let i = 0; i < count; i++) words.push({...template, id: crypto.randomUUID(), citationForm: {}, homographNumber: 0,
      lexemeForm: {seh: (letter || '-') + (letters[(l + i) % letters.length] || 'a') + (i % 5 ? (letters[(l * 3 + i * 5) % letters.length] || 'o') : '')}, __l: l});
  });
  api._entries = words;
  api.getFilteredSortedEntries = (query: string, options: any) => {
    const found = api._entries.filter((e: any) => !query || e.lexemeForm.seh.includes(query));
    return options?.order?.ascending === false ? found.reverse() : found;
  };
  api.getEntryLetters = async (query: string, options: any) => {
    const list = api.getFilteredSortedEntries(query, options);
    return list.flatMap((e: any, index: number) => index && list[index - 1].__l === e.__l ? [] : [{letter: letters[e.__l], index}]);
  };
  api.getEntryIndex = async (id: string, query: string, options: any) => api.getFilteredSortedEntries(query, options).findIndex((e: any) => e.id === id);
  return api.updateEntry(words[0], words[0]);
}
