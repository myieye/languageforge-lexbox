
export enum BrowseParam {
  EntryId = 'entryId',
  EntryOpen = 'entryOpen',
  CommentsOpen = 'commentsOpen',
}

export enum ReversalParam {
  WritingSystem = 'ws',
  Search = 'q',
}

export enum ActivityParam {
  CommitId = 'commitId',
  CommitOpen = 'commitOpen',
}

export enum MergeParam {
  EntryId = 'entryId',
  OtherId = 'otherId',
}

/** The merge page of two words, opened from the first one */
export function mergeParams(entryId: string, otherId: string): string {
  return `${MergeParam.EntryId}=${encodeURIComponent(entryId)}&${MergeParam.OtherId}=${encodeURIComponent(otherId)}`;
}

/** For the merge page when it is opened from the list of possible duplicates, so that it leads back there */
export const FROM_DUPLICATES = {fromDuplicates: true};
export function cameFromDuplicates(): boolean {
  return !!(history.state as Partial<typeof FROM_DUPLICATES> | null)?.fromDuplicates;
}

/**
 * Returns the query params needed to navigate to a specific entry in the browse view.
 * Always use this instead of constructing entryId params manually — entryOpen=true is
 * required for the entry to be visible on mobile.
 */
export function entryBrowseParams(entryId: string): string {
  return `${BrowseParam.EntryId}=${encodeURIComponent(entryId)}&${BrowseParam.EntryOpen}=true`;
}
