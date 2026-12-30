import {resource} from 'runed';
import {useProjectContext} from '$project/project-context.svelte';
import {onConnectionRestored} from '$lib/services/backend-connection';
import {useProjectEventBus} from '$lib/services/event-bus';

/** Of the whole project, whatever the list shows. */
export function useUnreadCommentCount(): {readonly current: number} {
  const projectContext = useProjectContext();
  const count = resource(
    () => (projectContext.features.comments ? projectContext.maybeApi : undefined),
    async (api, _previous, {signal}) => {
      const unread = await api?.countUnreadComments(undefined) ?? 0;
      signal.throwIfAborted();
      return unread;
    },
    {initialValue: 0, debounce: 500},
  );
  useProjectEventBus().onCommentsChanged(() => void count.refetch());
  // The comments of a deleted word don't count, until it is restored
  useProjectEventBus().onEntriesChanged(() => void count.refetch());
  onConnectionRestored(() => void count.refetch());
  return count;
}
