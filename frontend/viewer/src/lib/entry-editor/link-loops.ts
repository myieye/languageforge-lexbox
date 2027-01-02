import {unwrittenName} from '$lib/components/dictionary/unwritten-word';
import type {IEntry, ISense} from '$lib/dotnet-types';
import {useMiniLcmApi} from '$lib/services/service-provider';
import {pt} from '$lib/views/view-text';
import {useViewService} from '$lib/views/view-service.svelte';
import {useWritingSystemService} from '$project/data';
import {gt} from 'svelte-i18n-lingui';
import {linkLabel, linkLabelParts} from './sense-ref';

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
export function useRefuseLink() {
  const api = useMiniLcmApi();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();

  return async ({fromId, toId, picked, sense}: {fromId: string; toId: string; picked: IEntry; sense?: ISense}): Promise<string | undefined> => {
    const view = viewService.currentView;
    const headword = writingSystemService.viewBestHeadwordWithHomograph(picked, view) || unwrittenName(picked, writingSystemService.vernacular);
    // Someone else may have deleted it since it was listed. The backend leaves such a link out without a word.
    const [[current], isLoop] = await Promise.all([
      api.getEntriesByIds([picked.id]),
      closesLoop(fromId, toId, ids => api.getEntriesByIds(ids)),
    ]);
    if (!current || (sense && !current.senses.some(s => s.id === sense.id))) {
      const deleted = linkLabel({...linkLabelParts(writingSystemService, view, picked, sense?.id), headword}) ?? headword;
      return gt`Can't link ${deleted}, because it was deleted.`;
    }
    if (!isLoop) return undefined;
    return pt(
      gt`Can't link ${headword}, because it would make a circle: an entry can't be a variant or component of itself, also not through other entries.`,
      gt`Can't link ${headword}, because it would make a circle: a word can't be a variant or part of itself, also not through other words.`,
      view);
  };
}
