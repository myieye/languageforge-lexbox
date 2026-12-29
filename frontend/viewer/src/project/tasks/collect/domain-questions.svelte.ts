import {useWritingSystemService} from '$project/data';

/** SIL's English questions, for projects that use English for analysis. */
export function useDomainQuestions() {
  const writingSystems = useWritingSystemService();
  const usesEnglish = $derived(writingSystems.analysisNoAudio.some(({wsId}) => /^en(-|$)/i.test(wsId)));
  let questions = $state.raw<Record<string, string[]>>();
  void import('$lib/semantic-domains/questions.en.json').then(module => questions = module.default);

  return {
    get loading() { return usesEnglish && !questions; },
    of: (domainId: string): string[] => usesEnglish ? questions?.[domainId] ?? [] : [],
  };
}
