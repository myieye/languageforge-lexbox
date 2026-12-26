import {beforeEach, describe, expect, it, vi} from 'vitest';
import type {ISemanticDomain, IWritingSystem} from '$lib/dotnet-types';
import type * as SemanticDomains from './semantic-domains';
import {useSemanticDomainSearch} from './semantic-domain-search.svelte';

const SING = {id: 'de6b15d3-6409-4998-b03d-903133f4ad70', code: '4.2.3.3', name: {en: 'Sing', fr: 'Chanter'}};

const project = vi.hoisted(() => ({analysis: [] as string[]}));

vi.mock('./semantic-domains', async (importOriginal) => ({
  ...(await importOriginal<typeof SemanticDomains>()),
  useSemanticDomains: () => ({current: [SING]}),
}));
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
    await vi.waitFor(() => expect(search('choir')).toEqual([{option: SING, reason: 'choir'}]));
  });

  it('leaves the English words out of a project without English', async () => {
    project.analysis = ['fr', 'enm']; // enm is Middle English
    const {search, label} = useSemanticDomainSearch();
    expect(label(SING as unknown as ISemanticDomain)).toBe('4.2.3.3 Chanter');
    search('choir');
    await import('$lib/semantic-domains/example-words.en.json');
    await new Promise((resolve) => setTimeout(resolve));
    expect(search('choir')).toEqual([]);
    expect(search('chanter')).toHaveLength(1);
  });

  it('tries again when the English words fail to load', async () => {
    const load = vi.fn<() => Promise<Record<string, string>>>().mockRejectedValueOnce(new Error('offline')).mockResolvedValue({[SING.id]: 'choir'});
    const errors: unknown[] = [];
    const onError = (error: unknown) => errors.push(error);
    process.on('unhandledRejection', onError);
    try {
      const {search} = useSemanticDomainSearch(load);
      expect(search('sing')).toHaveLength(1);
      await vi.waitFor(() => expect(errors).toHaveLength(1)); // reported like any other error
      search('choir');
      await vi.waitFor(() => expect(search('choir')).toHaveLength(1));
      expect(load).toHaveBeenCalledTimes(2);
    } finally {
      process.off('unhandledRejection', onError);
    }
  });
});
