import {resource} from 'runed';
import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
import type {IEntryComments} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IEntryComments';
import {ThreadStatus} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ThreadStatus';
import {onConnectionRestored} from '$lib/services/backend-connection';
import {useProjectEventBus} from '$lib/services/event-bus';
import {useFeatures} from '$lib/services/feature-service';
import {useMiniLcmApi} from '$lib/services/service-provider';

export type SubjectSummary = {total: number, open: number, unread: number};

/** How many conversations there are about a word and each of its parts, and what is unread, whether the comments are open or not. */
export class EntryCommentSummary {
  readonly #threads;
  readonly #unread;

  constructor(entryId: () => string) {
    const api = useMiniLcmApi();
    const features = useFeatures();
    const id = () => features.comments ? entryId() : undefined;
    this.#threads = resource(id, async (id) => id ? (await api.getEntryComments(id)).threads : [],
      {initialValue: [] satisfies IEntryComments['threads']});
    this.#unread = resource(id, async (id) => id ? api.getUnreadCommentsForEntry(id) : [],
      {initialValue: [] satisfies IUserComment[]});
    const eventBus = useProjectEventBus();
    // A meaning that was moved here brings its conversations
    eventBus.onEntryUpdated((id) => {
      if (id === entryId()) void this.#threads.refetch();
    });
    // Live when comments arrive via sync
    eventBus.onCommentsChanged(({readStatusOnly}) => {
      if (!readStatusOnly) void this.#threads.refetch();
      void this.#unread.refetch();
    });
    onConnectionRestored(() => {
      void this.#threads.refetch();
      void this.#unread.refetch();
    });
  }

  get unread(): IUserComment[] {
    return this.#unread.current;
  }

  setUnread(comments: IUserComment[]): void {
    this.#unread.mutate(comments);
  }

  async refetchUnread(): Promise<void> {
    await this.#unread.refetch();
  }

  of(subjectId: string): SubjectSummary {
    const threads = this.#threads.current.filter(thread => thread.subjectId === subjectId);
    return {
      total: threads.length,
      open: threads.filter(({status}) => status === ThreadStatus.Open).length,
      unread: this.unread.filter(({commentThreadId}) => threads.some(({id}) => id === commentThreadId)).length,
    };
  }
}
