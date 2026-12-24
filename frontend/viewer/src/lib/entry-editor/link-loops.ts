import type {IEntry} from '$lib/dotnet-types';
import {useMiniLcmApi} from '$lib/services/service-provider';
import {pt} from '$lib/views/view-text';
import {useViewService} from '$lib/views/view-service.svelte';
import {useWritingSystemService} from '$project/data';
import {gt} from 'svelte-i18n-lingui';

/**
 * Whether `toId` already leads to `fromId`, over components and "variant of" links alike. Links to a sense count as
 * links to its entry. The API refuses such a link too (LinkGraph.cs), but only once it is in the edited entry.
 */
export async function closesLoop(
  fromId: string, toId: string,
  getEntriesByIds: (ids: string[]) => Promise<Pick<IEntry, 'components' | 'variantOf'>[]>,
): Promise<boolean> {
  const seen = new Set<string>();
  let next = [toId];
  while (next.length) {
    if (next.includes(fromId)) return true;
    next.forEach(id => seen.add(id));
    const entries = await getEntriesByIds(next);
    const linked = entries.flatMap(e => [...e.components.map(c => c.componentEntryId), ...e.variantOf.map(v => v.mainEntryId)]);
    next = [...new Set(linked)].filter(id => !seen.has(id));
  }
  return false;
}

/** The reason not to link two entries, for the dialog that picked one of them. From the complex form or variant to its component or main entry. */
export function useRefuseLoop() {
  const api = useMiniLcmApi();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();

  return async ({fromId, toId, picked}: {fromId: string; toId: string; picked: IEntry}): Promise<string | undefined> => {
    if (!await closesLoop(fromId, toId, ids => api.getEntriesByIds(ids))) return undefined;
    const view = viewService.currentView;
    const headword = writingSystemService.viewBestHeadwordWithHomograph(picked, view) || gt`Untitled`;
    return pt(
      gt`Can't link ${headword}, because it would make a circle: an entry can't be a variant or component of itself, also not through other entries.`,
      gt`Can't link ${headword}, because it would make a circle: a word can't be a variant or part of itself, also not through other words.`,
      view);
  };
}
