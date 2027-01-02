import {resource} from 'runed';
import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
import {ThreadStatus} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ThreadStatus';
import {onConnectionRestored} from '$lib/services/backend-connection';
import {useProjectEventBus} from '$lib/services/event-bus';
import {useFeatures} from '$lib/services/feature-service';
import {useMiniLcmApi} from '$lib/services/service-provider';

export type SubjectSummary = {total: number, open: number, unread: number};

type OfEntry<T> = {id?: string, items: T[]};

/** How many conversations there are about a word and each of its parts, and what is unread, whether the comments are open or not. */
export class EntryCommentSummary {
  readonly #entryId: () => string | undefined;
  readonly #threads;
  readonly #unread;

  constructor(entryId: () => string) {
    const api = useMiniLcmApi();
    const features = useFeatures();
    const id = () => features.comments ? entryId() : undefined;
    const ofEntry = <T>(load: (id: string) => Promise<T[]>) => resource(id, async (id, _previous, {signal}): Promise<OfEntry<T>> => {
      const items = id ? await load(id) : [];
      signal.throwIfAborted(); // or an answer about the entry before could come last and win
      return {id, items};
    }, {initialValue: {items: []} satisfies OfEntry<T>});
    this.#entryId = id;
    this.#threads = ofEntry(async (id) => (await api.getEntryComments(id)).threads);
    this.#unread = ofEntry((id) => api.getUnreadCommentsForEntry(id));
    const eventBus = useProjectEventBus();
    // A meaning that was moved here brings its conversations, read or not
    eventBus.onEntryUpdated((id) => {
      if (id === entryId()) void this.refetch();
    });
    // Live when comments arrive via sync
    eventBus.onCommentsChanged(({readStatusOnly}) => {
      if (!readStatusOnly) void this.#threads.refetch();
      void this.#unread.refetch();
    });
    onConnectionRestored(() => void this.refetch());
  }

  get unread(): IUserComment[] {
    return this.#shown(this.#unread.current);
  }

  setUnread(comments: IUserComment[]): void {
    this.#unread.mutate({id: this.#entryId(), items: comments});
  }

  /** Nothing while those of another entry are still there */
  #shown<T>({id, items}: OfEntry<T>): T[] {
    return id === this.#entryId() ? items : [];
  }

  async refetch(): Promise<void> {
    await Promise.all([this.#threads.refetch(), this.#unread.refetch()]);
  }

  of(subjectId: string): SubjectSummary {
    const threads = this.#shown(this.#threads.current).filter(thread => thread.subjectId === subjectId);
    return {
      total: threads.length,
      open: threads.filter(({status}) => status === ThreadStatus.Open).length,
      unread: this.unread.filter(({commentThreadId}) => threads.some(({id}) => id === commentThreadId)).length,
    };
  }
}
