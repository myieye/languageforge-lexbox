import type {IMiniLcmJsInvokable, IQueryOptions} from '$lib/dotnet-types';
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
