import type {IAllomorph, IEntry} from '$lib/dotnet-types';
import {useFeatures} from '$lib/services/feature-service';
import {useProjectEventBus} from '$lib/services/event-bus';
import {useMiniLcmApi} from '$lib/services/service-provider';
import {resource} from 'runed';
import type {ReadonlyDeep} from 'type-fest';

export type AlternateForms = {
  readonly current: IAllomorph[];
  /** The last try to load them failed, so {@link current} can be empty or outdated */
  readonly failed: boolean;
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
    async (id, _previousId, {signal, data}: {signal: AbortSignal, data?: {id: string, allomorphs: IAllomorph[], failed: boolean}}) => {
      if (!id) return undefined;
      try {
        const allomorphs = await api.getAllomorphs(id);
        signal.throwIfAborted();
        return {id, allomorphs, failed: false};
      } catch (error) {
        signal.throwIfAborted();
        console.error('Failed to load allomorphs', error);
        return {id, allomorphs: data?.id === id ? data.allomorphs : [], failed: true};
      }
    },
  );

  async function refresh() {
    if (entryId) await loaded.refetch();
  }
  useProjectEventBus().onEntryUpdated(id => {
    if (id === entryId) void refresh();
  });

  const current = $derived(loaded.current?.id === entryId ? loaded.current : undefined);
  const alternateForms = $derived(current?.allomorphs.filter(a => !a.isLexemeForm) ?? []);
  return {
    get current() {
      return alternateForms;
    },
    get failed() {
      return !!current?.failed;
    },
    refresh,
  };
}
