/* eslint-disable svelte/prefer-svelte-reactivity -- see `entries` and `newestLoad` */
import type {IEntry} from '$lib/dotnet-types';
import {useProjectEventBus} from '$lib/services/event-bus';
import {onConnectionRestored} from '$lib/services/backend-connection';
import {useMiniLcmApi} from '$lib/services/service-provider';
import {untrack} from 'svelte';

/**
 * The entries an entry links to, loaded beside it so they never enter the edited entry and its update diff.
 * An entry is undefined until it has loaded and after it is deleted; callers fall back to the link's own headword.
 * Call during component init.
 */
export function useLinkedEntries(getIds: () => string[]): {get(id: string): IEntry | undefined} {
  const api = useMiniLcmApi();
  const eventBus = useProjectEventBus();
  // Replaced as a whole: with a SvelteMap, each of thousands of loaded entries would notify each of thousands of links
  let entries = $state.raw<ReadonlyMap<string, IEntry>>(new Map());
  // Not reactive, because the effect below reads and writes it
  const newestLoad = new Map<string, number>();
  let loadCount = 0;

  async function load(ids: string[]): Promise<void> {
    if (!ids.length) return;
    const loadNumber = ++loadCount;
    ids.forEach(id => newestLoad.set(id, loadNumber));
    const loaded = await api.getEntriesByIds(ids);
    // skip a link removed mid-load and a reply that a newer load or a delete has overtaken
    function isNewest(id: string): boolean {
      return newestLoad.get(id) === loadNumber;
    }
    // one that isn't in the reply was deleted
    replace(ids.filter(isNewest), loaded.filter(({id}) => isNewest(id)));
  }

  function replace(ids: string[], loaded: IEntry[] = []): void {
    if (!ids.length) return;
    const next = new Map(entries);
    ids.forEach(id => next.delete(id));
    loaded.forEach(entry => next.set(entry.id, entry));
    entries = next;
  }

  $effect(() => {
    const ids = new Set(getIds());
    const removed = [...newestLoad.keys()].filter(id => !ids.has(id));
    removed.forEach(id => newestLoad.delete(id));
    untrack(() => replace(removed));
    void load([...ids].filter(id => !newestLoad.has(id)));
  });

  eventBus.onEntriesChanged(event => {
    const deleted = event.deletedEntryIds.filter(id => newestLoad.has(id));
    deleted.forEach(id => newestLoad.set(id, ++loadCount));
    replace(deleted);
    void load(event.changedEntryIds.filter(id => newestLoad.has(id)));
  });

  // Changes made meanwhile sent no events
  onConnectionRestored(() => void load([...newestLoad.keys()]));

  return {get: id => entries.get(id)};
}
