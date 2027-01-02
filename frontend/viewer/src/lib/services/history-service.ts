import {
  ActivitySort,
  type IActivityAuthor,
  type IActivityChangeType,
  type IActivityQuery,
  type IChangeContext,
  type IDeletedEntry,
  type IDeletedParts,
  type IProjectActivity,
  type IRestoredEntry,
  type IVersionRestore,
  type IVersionRestores,
} from '$lib/dotnet-types';
import type {
  IHistoryServiceJsInvokable
} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';

export function useHistoryService() {
  const projectContext = useProjectContext()
  return new HistoryService(projectContext);
}

export type {IActivityQuery, IActivityAuthor, IActivityChangeType};

export class HistoryService {

  get historyApi(): IHistoryServiceJsInvokable | undefined {
    return this.projectContext.historyService;
  }

  constructor(private projectContext: ProjectContext) {
  }

  get loaded() {
    return Boolean(this.projectContext.historyService);
  }

  async load(objectId: string) {
    this.ensureLoaded();
    const data = await this.historyApi.getHistory(objectId);
    if (!Array.isArray(data)) {
      console.error('Invalid history data', data);
      return [];
    }
    // Reverse the history so that the most recent changes are at the top
    return data.toReversed();
  }

  /** What makes a reviewed word need another look, newest first */
  async changesSinceReview(entryId: string): Promise<IProjectActivity[]> {
    this.ensureLoaded();
    return await this.historyApi.changesSinceReview(entryId);
  }

  async listActivityAuthors(): Promise<IActivityAuthor[]> {
    this.ensureLoaded();
    return await this.historyApi.listActivityAuthors();
  }

  async listActivityChangeTypes(): Promise<IActivityChangeType[]> {
    this.ensureLoaded();
    return await this.historyApi.listActivityChangeTypes();
  }

  async activity(skip: number, take: number, query?: IActivityQuery): Promise<IProjectActivity[]> {
    this.ensureLoaded();
    return await this.historyApi.projectActivity(
        skip,
        take,
        query?.authorFilterKeys,
        query?.changeTypeKeys,
        query?.sort ?? ActivitySort.NewestFirst);
  }

  async loadChangeContext(commitId: string, changeIndex: number): Promise<IChangeContext> {
    this.ensureLoaded();
    return this.historyApi.loadChangeContext(commitId, changeIndex);
  }

  /** Undefined when the entry isn't deleted, was never here, or the project has no history (FieldWorks projects). */
  async getDeletedEntry(entryId: string): Promise<IDeletedEntry | undefined> {
    return await this.historyApi?.getDeletedEntry(entryId) ?? undefined;
  }

  async restoreEntry(entryId: string): Promise<IRestoredEntry> {
    this.ensureLoaded();
    return this.historyApi.restoreEntry(entryId);
  }

  /** The senses and examples that were deleted from an entry. */
  async getDeletedParts(entryId: string): Promise<IDeletedParts> {
    this.ensureLoaded();
    return this.historyApi.getDeletedParts(entryId);
  }

  /** Restores a sense or an example. */
  async restorePart(partId: string): Promise<IRestoredEntry> {
    this.ensureLoaded();
    return this.historyApi.restorePart(partId);
  }

  /** What undoing a change and going back to the version after it would change. */
  async getVersionRestores(commitId: string, objectId: string): Promise<IVersionRestores> {
    this.ensureLoaded();
    return this.historyApi.getVersionRestores(commitId, objectId);
  }

  /** False when nothing was written, because the object has changed since `getVersionRestores`. */
  async restoreVersion(commitId: string, objectId: string, {undo, currentSnapshotId}: IVersionRestore): Promise<boolean> {
    this.ensureLoaded();
    return this.historyApi.restoreVersion(commitId, objectId, undo, currentSnapshotId);
  }

  private ensureLoaded(): asserts this is {loaded: true, historyApi: IHistoryServiceJsInvokable} {
    if (!this.loaded) {
      throw new Error('HistoryService not loaded');
    }
  }
}
