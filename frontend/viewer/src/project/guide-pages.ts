import type {View} from './ProjectSidebar.svelte';

/** Lists every page of the guide, for views without a page of their own */
export const guideStartPage = 'fw-lite/';

/** The page in docs/site about a view */
export const guidePages: Partial<Record<View, string>> = {
  tasks: 'fw-lite/tasks',
};

export function guidePageFor(uri: string | undefined): string {
  return Object.entries(guidePages).find(([view]) => uri?.endsWith(`/${view}`))?.[1] ?? guideStartPage;
}
