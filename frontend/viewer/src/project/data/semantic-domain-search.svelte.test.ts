import {beforeEach, describe, expect, it, vi} from 'vitest';
import type {IWritingSystem} from '$lib/dotnet-types';
import {useSemanticDomainSearch} from './semantic-domain-search.svelte';

const SING = {id: 'de6b15d3-6409-4998-b03d-903133f4ad70', code: '4.2.3.3', name: {en: 'Sing', fr: 'Chanter'}};

const project = vi.hoisted(() => ({analysis: [] as string[]}));

vi.mock('./semantic-domains', () => ({useSemanticDomains: () => ({current: [SING]})}));
vi.mock('./writing-system-service.svelte', () => ({
  useWritingSystemService: () => ({
    get analysisNoAudio() {
      return project.analysis.map((wsId) => ({wsId}) as IWritingSystem);
    },
    pickBestAlternative: (name: Record<string, string>) => name[project.analysis[0]] ?? '',
  }),
}));

describe('useSemanticDomainSearch', () => {
  beforeEach(() => {
    project.analysis = ['en'];
  });

  it.each([[['en']], [['fr', 'en-GB']]])('finds English example words when the analysis languages are %s', async (analysis) => {
    project.analysis = analysis;
    const {search} = useSemanticDomainSearch();
    expect(search('choir')).toEqual([]); // starts loading the words
    await vi.waitFor(() => expect(search('choir')).toHaveLength(1));
  });

  it('leaves the English words out of a project without English', async () => {
    project.analysis = ['fr'];
    const {search} = useSemanticDomainSearch();
    search('choir');
    await import('$lib/semantic-domains/example-words.en.json');
    await new Promise((resolve) => setTimeout(resolve));
    expect(search('choir')).toEqual([]);
    expect(search('chanter')).toHaveLength(1);
  });
});
