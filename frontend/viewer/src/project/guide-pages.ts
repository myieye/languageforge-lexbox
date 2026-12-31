import type {View} from './ProjectSidebar.svelte';

/** Lists every page of the guide, for views without a page of their own */
export const guideStartPage = 'fw-lite/';

/** The page in docs/site about a view */
export const guidePages: Partial<Record<View, string>> = {
  'add-words': 'fw-lite/add-words',
  tasks: 'fw-lite/tasks',
  reversal: 'fw-lite/meaning-index',
  duplicates: 'fw-lite/merge-words',
  activity: 'fw-lite/activity',
};

export function guidePageFor(uri: string | undefined): string {
  return Object.entries(guidePages).find(([view]) => uri?.endsWith(`/${view}`))?.[1] ?? guideStartPage;
}
