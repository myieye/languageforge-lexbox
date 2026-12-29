import type {IAllomorph, IEntry} from '$lib/dotnet-types';
import {useFeatures} from '$lib/services/feature-service';
import {useProjectEventBus} from '$lib/services/event-bus';
import {useMiniLcmApi} from '$lib/services/service-provider';
import {resource} from 'runed';
import type {ReadonlyDeep} from 'type-fest';

/**
 * The entry's forms apart from its lexeme form. Loaded beside the entry, so they can't enter its update diff.
 * Pass undefined to load nothing. Call during component init.
 */
export function useAlternateForms(getEntry: () => ReadonlyDeep<IEntry> | undefined): {readonly current: IAllomorph[]} {
  const api = useMiniLcmApi();
  const features = useFeatures();
  const entryId = $derived(features.allomorphs ? getEntry()?.id : undefined);

  const allomorphs = resource(
    () => entryId,
    async (id, _previousId, {signal}) => {
      const loaded = id ? await api.getAllomorphs(id) : [];
      signal.throwIfAborted();
      return loaded;
    },
    {initialValue: [] satisfies IAllomorph[]},
  );

  useProjectEventBus().onEntryUpdated(id => {
    if (id === entryId) void allomorphs.refetch();
  });

  const current = $derived(allomorphs.current.filter(a => a.entryId === entryId && !a.isLexemeForm));
  return {
    get current() {
      return current;
    },
  };
}
