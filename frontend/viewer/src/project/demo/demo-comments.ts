import {useLocalAuthorName} from '$lib/author/local-author-name.svelte';
import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
import {SubjectType} from '$lib/dotnet-types/generated-types/MiniLcm/Models/SubjectType';
import {ThreadStatus} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ThreadStatus';
import type {ProjectEventBus} from '$lib/services/event-bus';
import type {InMemoryDemoApi} from './in-memory-demo-api';

const LOCAL_AUTHOR_ID = 'anonymous:demo';

/** Turns on comments in the demo for someone without a Lexbox account, with an unread one from somebody else on each of the given words. */
export async function setupDemoComments(api: InMemoryDemoApi, eventBus: ProjectEventBus, unreadOnEntries: string[]): Promise<void> {
  const localName = useLocalAuthorName();
  let unread: IUserComment[] = [];
  const supportedFeatures = api.supportedFeatures.bind(api);
  const createCommentThread = api.createCommentThread.bind(api);
  const addUserComment = api.addUserComment.bind(api);
  function author() {
    return {authorId: LOCAL_AUTHOR_ID, authorName: localName.current || undefined};
  }

  for (const [index, subjectId] of unreadOnEntries.entries()) {
    const now = new Date().toISOString();
    const comment: IUserComment = {
      id: `unread-${index}`, commentThreadId: `thread-${index}`, text: `Is this right? (${index})`,
      authorId: 'someone-else', authorName: 'Someone Else', createdAt: now, updatedAt: now,
    };
    await createCommentThread(
      {id: comment.commentThreadId, subjectId, subjectType: SubjectType.Entry, status: ThreadStatus.Open, createdAt: now, updatedAt: now}, comment);
    unread.push(comment);
  }

  Object.assign(api, {
    supportedFeatures: async () => ({...await supportedFeatures(), comments: true, commentWrite: true}),
    getCommentAuthor: () => Promise.resolve({id: LOCAL_AUTHOR_ID, name: localName.current || undefined, ownIds: [LOCAL_AUTHOR_ID], needsName: !localName.current}),
    createCommentThread: (thread, comment) => createCommentThread(thread, {...comment, ...author()}),
    addUserComment: (threadId, comment) => addUserComment(threadId, {...comment, ...author()}),
    countUnreadComments: () => Promise.resolve(unread.length),
    getUnreadCommentsForSubject: (_type, subjectId) =>
      Promise.resolve(unread.filter(comment => unreadOnEntries[Number(comment.commentThreadId.split('-')[1])] === subjectId)),
    markCommentThreadRead: (threadId) => {
      unread = unread.filter(comment => comment.commentThreadId !== threadId);
      return Promise.resolve();
    },
    markAllCommentsRead: () => {
      unread = [];
      eventBus.notifyCommentsChanged();
      return Promise.resolve();
    },
  } satisfies Partial<InMemoryDemoApi>);
  eventBus.notifyCommentsChanged();
}
