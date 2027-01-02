import type {IMiniLcmJsInvokable, IQueryOptions, IWritingSystem} from '$lib/dotnet-types';
import type {WritingSystemService} from '$project/data';
import {expect, it} from 'vitest';
import {DashboardStats} from './dashboard-stats.svelte';

type Sense = Partial<Record<'pos' | 'domain' | 'example', true>>;

/** As the backend reads these filters: one sense that lacks it is enough, and no sense lacks anything */
const lacking: Record<string, (senses: Sense[]) => boolean> = {
  'Senses=null': senses => !senses.length,
  'Senses.PartOfSpeechId=': senses => senses.some(({pos}) => !pos),
  'Senses.SemanticDomains=null': senses => senses.some(({domain}) => !domain),
  'Senses.ExampleSentences=null': senses => senses.some(({example}) => !example),
};

it('counts the entries in which every sense has it, and none without senses', async () => {
  const all: Sense = {pos: true, domain: true, example: true};
  const entries: Sense[][] = [[], [all], [all, all], [all, {}], [{pos: true}]];
  const api = {
    countEntries: (_: string, options?: IQueryOptions) => Promise.resolve(entries.filter(senses =>
      !options?.filter || options.filter.gridifyFilter!.split('|').some(part => lacking[part](senses))).length),
    getWritingSystems: () => Promise.resolve({vernacular: [], analysis: []}),
  } as unknown as IMiniLcmJsInvokable;
  const stats = new DashboardStats({vernacular: [], analysis: []} as unknown as WritingSystemService);
  await stats.load(api);
  expect(stats).toMatchObject({
    entriesWithSenses: {filled: 4, total: 5},
    entriesWithPartOfSpeech: {filled: 3, total: 4},
    entriesWithSemanticDomains: {filled: 2, total: 4},
    entriesWithExamples: {filled: 2, total: 4},
  });
});

it('counts example sentences among the entries that have senses, in each writing system too', async () => {
  const seh = {wsId: 'seh', abbreviation: 'Sen', isAudio: false} as unknown as IWritingSystem;
  const counts: Record<string, number> = {
    'Senses=null': 100,
    'Senses=null|Senses.ExampleSentences=null': 103,
    // Skips the 100 without senses
    'Senses.ExampleSentences=null|Senses.ExampleSentences.ExistingSentence[seh]=': 3,
  };
  const api = {
    countEntries: (_: string, options?: IQueryOptions) => Promise.resolve(options?.filter ? counts[options.filter.gridifyFilter!] ?? 0 : 110),
  } as unknown as IMiniLcmJsInvokable;
  const stats = new DashboardStats({vernacular: [seh], analysis: []} as unknown as WritingSystemService);
  await stats.load(api);
  expect(stats.entriesWithExamples).toMatchObject({filled: 7, total: 10});
  expect(stats.vernacular![0].exampleSentence).toMatchObject({filled: 7, total: 10});
});
