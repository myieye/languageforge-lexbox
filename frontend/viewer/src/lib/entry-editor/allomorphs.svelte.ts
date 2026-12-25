import type {IAllomorph, IEntry} from '$lib/dotnet-types';
import {useFeatures} from '$lib/services/feature-service';
import {onConnectionRestored} from '$lib/services/backend-connection';
import {useProjectEventBus} from '$lib/services/event-bus';
import {useMiniLcmApi} from '$lib/services/service-provider';
import {resource} from 'runed';
import type {ReadonlyDeep} from 'type-fest';

export type AlternateFormsResource = {
  readonly current: IAllomorph[];
  readonly loaded: boolean;
  refresh(): Promise<void>;
};

/**
 * The entry's forms apart from its lexeme form. Loaded beside the entry, so they can't enter its update diff.
 * Pass undefined to load nothing. Call during component init.
 */
export function useAlternateForms(getEntry: () => ReadonlyDeep<IEntry> | undefined): AlternateFormsResource {
  const api = useMiniLcmApi();
  const features = useFeatures();
  const entryId = $derived(features.allomorphs ? getEntry()?.id : undefined);

  const allomorphs = resource(
    () => entryId,
    async (id, _previousId, {signal}) => {
      const loaded = id ? await api.getAllomorphs(id) : [];
      signal.throwIfAborted();
      return {id, loaded};
    },
  );

  async function refresh() {
    if (entryId) await allomorphs.refetch();
  }
  useProjectEventBus().onEntryUpdated(id => {
    if (id === entryId) void refresh();
  });
  onConnectionRestored(() => void refresh());

  const loaded = $derived(!!entryId && allomorphs.current?.id === entryId);
  const current = $derived(loaded ? allomorphs.current!.loaded.filter(a => !a.isLexemeForm) : []);
  return {
    get current() {
      return current;
    },
    get loaded() {
      return loaded;
    },
    refresh,
  };
}
