import {ReviewState, type IEntryReview} from '$lib/dotnet-types';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import type {IProjectActivity} from '$lib/dotnet-types/generated-types/LcmCrdt/IProjectActivity';

interface DemoChange {
  id: string;
  author: string;
  date: Date;
  change: object;
}

interface DemoMark {
  seen: Set<string>;
  author: string;
  date: Date;
}

// eslint-disable-next-line @typescript-eslint/naming-convention -- as it is stored
const EDIT = {$type: 'jsonPatch:Entry', PatchDocument: [{op: 'replace', path: '/Note/en', value: {Spans: [{Text: 'also of animals', Ws: 'en'}]}}]};

/** Marks as the backend has them: what makes a word need another look is every change that its reviewer didn't have. */
export class DemoReviews {
  #changes = new Map<string, DemoChange[]>();
  #marks = new Map<string, DemoMark>();
  #id = 0;

  addChange(entryId: string, author = 'Demo User', date = new Date()) {
    const changes = this.#changes.get(entryId) ?? [];
    this.#changes.set(entryId, [...changes, {id: `demo-change-${++this.#id}`, author, date, change: EDIT}]);
  }

  hasMarks(): boolean {
    return this.#marks.size > 0;
  }

  /** The demo keeps no other history. Its features don't offer it, so nothing else is asked for. */
  readonly history = {
    changesSinceReview: (entryId: string) => Promise.resolve(this.changesSince(entryId)),
    listActivityAuthors: () => Promise.resolve([]),
  } as Partial<IHistoryServiceJsInvokable> as IHistoryServiceJsInvokable;

  mark(entryId: string, seen: string[], author = 'Demo User', date = new Date()): boolean {
    if (this.get(entryId).state === ReviewState.Reviewed) return false;
    this.#marks.set(entryId, {seen: new Set(seen), author, date});
    return true;
  }

  unmark(entryId: string) {
    this.#marks.delete(entryId);
  }

  get(entryId: string): IEntryReview {
    const mark = this.#marks.get(entryId);
    return {
      entryId,
      state: !mark ? ReviewState.NotReviewed : this.#unseen(entryId).length ? ReviewState.ChangedSince : ReviewState.Reviewed,
      reviewedAt: mark?.date.toISOString(),
      authorId: mark?.author,
      authorName: mark?.author,
      seen: (this.#changes.get(entryId) ?? []).map(({id}) => id),
    };
  }

  changesSince(entryId: string): IProjectActivity[] {
    return this.#unseen(entryId).toReversed().map(({id, author, date, change}) => ({
      commitId: id,
      timestamp: date.toISOString(),
      metadata: {authorId: author, authorName: author, extraMetadata: {}},
      changes: [{entity: {commitId: id, entityId: entryId, index: 0, change}, info: {}}],
    }) as unknown as IProjectActivity);
  }

  #unseen(entryId: string): DemoChange[] {
    const mark = this.#marks.get(entryId);
    return mark ? (this.#changes.get(entryId) ?? []).filter(({id}) => !mark.seen.has(id)) : [];
  }
}
