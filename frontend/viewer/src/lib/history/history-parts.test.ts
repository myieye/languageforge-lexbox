import type {IEntry, IExampleSentence, ISense} from '$lib/dotnet-types';
import {FW_LITE_VIEW} from '$lib/views/view-data';
import type {WritingSystemService} from '$project/data';
import {describe, expect, it} from 'vitest';
import {historyParts} from './history-parts';

const writingSystems = {
  firstDefOrGlossVal: (sense: ISense) => sense.gloss.en,
  firstSentenceOrTranslationVal: (example: IExampleSentence) => example.id,
} as unknown as WritingSystemService;

function sense(id: string, parentSenseId?: string, examples: string[] = []): ISense {
  return {id, parentSenseId, gloss: {en: id}, exampleSentences: examples.map(example => ({id: example}))} as unknown as ISense;
}

describe('historyParts', () => {
  it('numbers subsenses as the entry does', () => {
    const entry = {senses: [sense('a', undefined, ['a1']), sense('b', 'a'), sense('c')]} as unknown as IEntry;
    expect(historyParts(entry, writingSystems, FW_LITE_VIEW).map(({id, label}) => [id, label])).toEqual([
      ['a', 'Meaning 1'],
      ['a1', 'Example 1'],
      ['b', 'Meaning 1.1'],
      ['c', 'Meaning 2'],
    ]);
  });
});
