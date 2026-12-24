import {useProjectContext} from '$project/project-context.svelte';

export interface Draft {
  word: string;
  gloss: string;
  /** Typed words that already exist, and that still need an answer */
  open?: Draft[];
}

/** Half-typed text, kept on the device for each domain. */
export function useCollectDrafts() {
  const prefix = `lab-collect-draft:${useProjectContext().projectCode}:`;
  return {
    read(domainId: string): Draft {
      const saved = localStorage.getItem(prefix + domainId);
      return saved ? JSON.parse(saved) as Draft : {word: '', gloss: ''};
    },
    write(domainId: string, draft: Draft) {
      if (draft.word || draft.gloss || draft.open?.length) localStorage.setItem(prefix + domainId, JSON.stringify(draft));
      else localStorage.removeItem(prefix + domainId);
    },
  };
}
