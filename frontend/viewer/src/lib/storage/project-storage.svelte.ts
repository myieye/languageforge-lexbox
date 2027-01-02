import {getContext, setContext} from 'svelte';

import type {IPreferencesService} from '$lib/dotnet-types/generated-types/FwLiteShared/Services';
import {StorageProp} from './storage-prop.svelte';
import {StoredList} from './stored-list.svelte';
import {StoredWordList} from './stored-word-list';
import {usePreferencesService} from '$lib/services/service-provider';

const projectStorageContextKey = Symbol('project-storage');

export function initProjectStorage(projectCode: string): ProjectStorage {
  let storage = getContext<ProjectStorage>(projectStorageContextKey);
  if (storage) throw new Error('ProjectStorage already initialized');

  const backend = usePreferencesService();
  storage = new ProjectStorage(projectCode, backend);
  setContext(projectStorageContextKey, storage);
  return storage;
}

export function useProjectStorage(): ProjectStorage {
  const storage = getContext<ProjectStorage>(projectStorageContextKey);
  if (!storage) throw new Error('ProjectStorage not initialized. Make sure to call initProjectStorage() in a parent component.');
  return storage;
}

/**
 * A StorageProp scoped to a specific project.
 * Keys are automatically prefixed with `project:{projectCode}:`.
 */
class ProjectStorageProp extends StorageProp {
  constructor(projectCode: string, key: string, backend: IPreferencesService) {
    super(`project:${projectCode}:${key}`, backend);
  }
}

export class ProjectStorage {
  #duplicateDecisions?: StoredList;
  #wordList?: StoredWordList;
  readonly currentView: ProjectStorageProp;
  readonly entryListViewMode: ProjectStorageProp;
  readonly dictionaryPreview: ProjectStorageProp;
  readonly recentTasks: ProjectStorageProp;
  readonly tasksHelpDismissed: ProjectStorageProp;
  readonly searchMatchDiacritics: ProjectStorageProp;
  readonly searchMoreFields: ProjectStorageProp;
  readonly audioOfferHidden: ProjectStorageProp;
  readonly reversalWritingSystem: ProjectStorageProp;
  readonly specialLetters: ProjectStorageProp;
  readonly addWordsTopic: ProjectStorageProp;

  constructor(private readonly projectCode: string, private readonly backend: IPreferencesService) {
    this.currentView = new ProjectStorageProp(projectCode, 'currentView', backend);
    this.entryListViewMode = new ProjectStorageProp(projectCode, 'entryListViewMode', backend);
    this.dictionaryPreview = new ProjectStorageProp(projectCode, 'dictionaryPreview', backend);
    this.recentTasks = new ProjectStorageProp(projectCode, 'recentTasks', backend);
    this.tasksHelpDismissed = new ProjectStorageProp(projectCode, 'tasksHelpDismissed', backend);
    this.searchMatchDiacritics = new ProjectStorageProp(projectCode, 'searchMatchDiacritics', backend);
    this.searchMoreFields = new ProjectStorageProp(projectCode, 'searchMoreFields', backend);
    this.audioOfferHidden = new ProjectStorageProp(projectCode, 'audioOfferHidden', backend);
    this.reversalWritingSystem = new ProjectStorageProp(projectCode, 'reversalWritingSystem', backend);
    this.specialLetters = new ProjectStorageProp(projectCode, 'specialLetters', backend);
    this.addWordsTopic = new ProjectStorageProp(projectCode, 'addWordsTopic', backend);
  }

  /** Only read when somebody looks for duplicates */
  get duplicateDecisions(): StoredList {
    return this.#duplicateDecisions ??= new StoredList(`project:${this.projectCode}:duplicateDecisions`, this.backend);
  }

  /** Only read on the page for adding words. A FieldWorks project and its copy share their code, but not their words. */
  wordListFor(projectType: string | undefined): StoredWordList {
    return this.#wordList ??= new StoredWordList(`project:${this.projectCode}:${projectType}:wordList`, this.backend);
  }
}
