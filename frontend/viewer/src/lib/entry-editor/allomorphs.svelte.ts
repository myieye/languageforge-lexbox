import type {IAllomorph, IEntry, INewAllomorphType} from '$lib/dotnet-types';
import {useFeatures} from '$lib/services/feature-service';
import {onConnectionRestored} from '$lib/services/backend-connection';
import {useProjectEventBus} from '$lib/services/event-bus';
import {useMiniLcmApi} from '$lib/services/service-provider';
import {resource} from 'runed';
import type {ReadonlyDeep} from 'type-fest';

export type AlternateForms = {
  readonly current: IAllomorph[];
  /** Undefined until it is loaded */
  readonly newType: INewAllomorphType | undefined;
  refresh(): Promise<void>;
};

/**
 * The entry's forms apart from its lexeme form. Loaded beside the entry, so they can't enter its update diff.
 * Pass undefined to load nothing. Call during component init.
 */
export function useAlternateForms(getEntry: () => ReadonlyDeep<IEntry> | undefined): AlternateForms {
  const api = useMiniLcmApi();
  const features = useFeatures();
  const entryId = $derived(features.allomorphs ? getEntry()?.id : undefined);

  const loaded = resource(
    () => entryId,
    async (id, _previousId, {signal}) => {
      if (!id) return undefined;
      const [allomorphs, newType] = await Promise.all([api.getAllomorphs(id), api.getNewAllomorphType(id)]);
      signal.throwIfAborted();
      return {id, allomorphs, newType};
    },
  );

  async function refresh() {
    if (entryId) await loaded.refetch();
  }
  useProjectEventBus().onEntryUpdated(id => {
    if (id === entryId) void refresh();
  });
  onConnectionRestored(() => void refresh());

  const current = $derived(loaded.current?.id === entryId ? loaded.current : undefined);
  const alternateForms = $derived(current?.allomorphs.filter(a => !a.isLexemeForm) ?? []);
  return {
    get current() {
      return alternateForms;
    },
    get newType() {
      return current?.newType;
    },
    refresh,
  };
}
