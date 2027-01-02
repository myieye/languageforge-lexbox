import {describe, expect, it} from 'vitest';
import {type IEntry, type IRichMultiString, type IWritingSystem, WritingSystemType} from '$lib/dotnet-types';
import {defaultEntry, defaultExampleSentence, defaultSense, defaultTranslation} from '$lib/utils';
import {hasSentence} from '$lib/utils/example-sentence';
import {demoFieldFilter, splitClauses} from '../demo/demo-field-filter';
import {TasksService} from './tasks-service';

const VERNACULAR = ['seh', 'pt', 'seh-Zxxx-x-audio'];
const ANALYSIS = ['en', 'pt'];
const TEXTS = ['', ' ', ' \t', '\u00a0', '\u2003 ', 'ant', ' bee '];

/** The same numbers in every run */
function seeded(seed: number) {
  let state = seed;
  return (below: number) => {
    state = (state * 48271) % 2147483647;
    return state % below;
  };
}

function randomEntries(seed: number, count: number): IEntry[] {
  const random = seeded(seed);
  const texts = (wsIds: string[]): IRichMultiString => Object.fromEntries(wsIds.filter(() => !random(3))
    .map(ws => [ws, {spans: Array.from({length: 1 + random(2)}, () => ({text: TEXTS[random(TEXTS.length)], ws}))}]));
  return Array.from({length: count}, () => {
    const entry = defaultEntry();
    entry.senses = Array.from({length: random(3)}, () => {
      const sense = defaultSense(entry.id);
      sense.exampleSentences = Array.from({length: random(3)}, () => ({
        ...defaultExampleSentence(sense.id),
        // "xx" is a writing system that isn't shown
        sentence: texts([...VERNACULAR, 'xx']),
        translations: Array.from({length: random(3)}, () => ({...defaultTranslation(), text: texts(ANALYSIS)})),
      }));
      return sense;
    });
    return entry;
  });
}

function writingSystem(wsId: string, type: WritingSystemType): IWritingSystem {
  return {id: wsId, wsId, type, isAudio: wsId.endsWith('audio'), name: wsId, abbreviation: wsId, font: '', exemplars: []};
}

describe('the filter of a task finds the words in which it has something to ask', () => {
  const vernacular = VERNACULAR.map(ws => writingSystem(ws, WritingSystemType.Vernacular));
  const analysis = ANALYSIS.map(ws => writingSystem(ws, WritingSystemType.Analysis));
  const tasks = [...TasksService.makeExampleSentenceTasks(vernacular), ...TasksService.makeTranslationTasks(analysis, vernacular)];
  const missing = {'Senses.ExampleSentences=null': (e: IEntry) => e.senses.some(s => !s.exampleSentences.some(hasSentence))};
  const entries = [1, 2, 3].flatMap(seed => randomEntries(seed, 300));

  it.each(tasks)('$id', (task) => {
    const clauses = splitClauses(task.gridifyFilter!).map(clause => demoFieldFilter(clause, missing));
    let found = 0;
    for (const entry of entries) {
      const matches = clauses.every(clause => clause!(entry));
      if (matches) found++;
      const inShown = !task.id.startsWith('example-translation') || entry.senses.some(s => s.exampleSentences
        .some(({sentence}) => hasSentence({sentence: Object.fromEntries(Object.entries(sentence).filter(([ws]) => ws !== 'xx'))})));
      expect(matches, JSON.stringify(entry.senses)).toBe(inShown && TasksService.subjects(task, entry).length > 0);
    }
    expect(found).toBeGreaterThan(50);
    expect(found).toBeLessThan(entries.length - 50);
  });
});
