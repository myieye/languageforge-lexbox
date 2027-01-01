/* eslint-disable @typescript-eslint/naming-convention */

import {
  DotnetService,
  AllomorphKind,
  type IAllomorph,
  type IMultiString,
  type INewAllomorphType,
  type IComplexFormComponent,
  type IComplexFormType,
  type ICreateEntryOptions,
  type IEntry,
  type IEntryOutline,
  type IExampleSentence,
  type ICommentAuthor,
  type IFilterQueryOptions,
  type IIndexQueryOptions,
  type IEntryLetter,
  type IGlossRow,
  type IGlossRowCount,
  type IGlossRowOptions,
  SortField,
  type ICheckedEntry,
  type IEntryReview,
  type IEntryWithReview,
  type ILanguageSuggestion,
  type IMiniLcmFeatures,
  type IMiniLcmJsInvokable,
  type IMorphTypeWithEntryCount,
  type IPartOfSpeech,
  type IPicture,
  type IProjectModel,
  type IPublication,
  type IQueryOptions,
  type ISemanticDomain,
  type ISense,
  type IServerProjects,
  type IVariant,
  type IVariantType,
  type IWordLetters,
  type IWritingSystem,
  type IWritingSystems,
  type WritingSystemType,
  type ICustomFieldDefinition,
  type ICustomView,
  type IPlugin,
  ViewBase,
  MorphTypeKind,
} from '$lib/dotnet-types';
import {examplePlugins} from '$lib/plugins/examples';
import {parsePluginManifest} from '$lib/plugins/plugin-manifest';
import {demoCustomFieldDefinitions, withParts} from './demo-custom-fields';
import {demoFieldFilter, splitClauses} from './demo-field-filter';
import {searchDemoLanguages} from './demo-languages';
import {demoPictureSvgs, entries, morphTypes, partsOfSpeech, projectName, variantTypes, writingSystems} from './demo-entry-data';

import {useWritingSystemService, WritingSystemService} from '../data/writing-system-service.svelte';
import {randomId} from '$lib/utils';
import {hasSentence} from '$lib/utils/example-sentence';
import {FwLitePlatform} from '$lib/dotnet-types/generated-types/FwLiteShared/FwLitePlatform';
import {ExtraSearchFields} from '$lib/dotnet-types/generated-types/MiniLcm/ExtraSearchFields';
import {SearchQuery} from '$lib/dotnet-types/generated-types/MiniLcm/SearchQuery';
import {copy} from '$lib/entry-editor/copy';
import {mergeDemoEntries, type DemoMerge} from './demo-merge';
import {countLetters} from './count-letters';
import {applyEdit, mergeEdit, same} from '$lib/entry-editor/merge-edit';
import {delay} from '$lib/utils/time';
import {initProjectContext, type ProjectContext} from '$project/project-context.svelte';
import type {ILateEdits} from '$lib/dotnet-types/generated-types/LcmCrdt/Merging/ILateEdits';
import type {IProjectData} from '$lib/dotnet-types/generated-types/LcmCrdt/IProjectData';
import type {IFwLiteConfig} from '$lib/dotnet-types/generated-types/FwLiteShared/IFwLiteConfig';
import {fallbackPlatformFeaturesService, refreshPlatformFeatures} from '$lib/services/platform-features-service';
import type {IReadFileResponseJs} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IReadFileResponseJs';
import {ReadFileResult} from '$lib/dotnet-types/generated-types/MiniLcm/Media/ReadFileResult';
import type {ISavedOver} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/ISavedOver';
import type {ILcmFileMetadata} from '$lib/dotnet-types/generated-types/MiniLcm/Media/ILcmFileMetadata';
import type {IUploadFileResponse} from '$lib/dotnet-types/generated-types/MiniLcm/Media/IUploadFileResponse';
import {UploadFileResult} from '$lib/dotnet-types/generated-types/MiniLcm/Media/UploadFileResult';
import {DownloadProjectByCodeResult} from '$lib/dotnet-types/generated-types/FwLiteShared/Projects/DownloadProjectByCodeResult';
import type {IOpenFromFolderResult} from '$lib/dotnet-types/generated-types/FwLiteShared/LocalSync/IOpenFromFolderResult';
import type {IServerStatus} from '$lib/dotnet-types/generated-types/FwLiteShared/Auth/IServerStatus';
import type {IFolderSyncSummary} from '$lib/dotnet-types/generated-types/FwLiteShared/LocalSync/IFolderSyncSummary';
import type {IUpdateService} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IUpdateService';
import {type IAvailableUpdate, UpdateResult} from '$lib/dotnet-types/generated-types/FwLiteShared/AppUpdate';
import type {ICustomFieldsChangedEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/ICustomFieldsChangedEvent';
import {FwEventType} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/FwEventType';
import type {IProjectEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IProjectEvent';
import {ProjectDataFormat} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ProjectDataFormat';
import {type EventBus, useEventBus, ProjectEventBus} from '$lib/services/event-bus';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import type {IJsEventListener} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IJsEventListener';
import {initProjectStorage} from '$lib/storage';
import type {IRichString} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IRichString';
import {demoSyncService, type DemoSyncState} from './demo-sync-state';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import {MorphTypesService} from '$project/data/morph-types.svelte';
import {PreferenceKey} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/PreferenceKey';
import {findTextMatches, foldText} from '$lib/utils/text-match';
import type {IReversalIndex} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IReversalIndex';
import type {IReversalIndexRow} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IReversalIndexRow';
import {useCustomViewService} from '$project/data/custom-view-service.svelte';
import {ReviewState} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ReviewState';
import {DemoReviews} from './demo-reviews';
import type {IEntryComments} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IEntryComments';
import type {ICommentThread} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ICommentThread';
import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
import type {SubjectType} from '$lib/dotnet-types/generated-types/MiniLcm/Models/SubjectType';
import type {ThreadStatus} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ThreadStatus';

function pickWs(ws: string, defaultWs: string): string {
  return ws === 'default' ? defaultWs : ws;
}

/** The order of HeadwordMatchRank in the backend's StringExtensions.cs, lowest first. */
function headwordMatchRank(headword: string, query: string, matchDiacritics = false): number {
  const [exact, loose] = [true, matchDiacritics].map(matchDiacritics =>
    foldText(headword, {matchDiacritics}).indexOf(foldText(query, {matchDiacritics})));
  if (loose < 0) return 5;
  if (loose > 0) return exact >= 0 ? 3 : 4;
  return exact === 0 ? 0 : exact > 0 ? 1 : 2;
}

/** GlossMatchRank in StringExtensions.cs: an exact gloss, an exact one in a list, then the less there is besides the query, which counts more inside another word. */
function glossMatchRank(gloss: string, query: string, matchDiacritics = false): number | undefined {
  function lettersBesides(text: string, matchDiacritics: boolean): number {
    const [folded, search] = [text.trim(), query].map(value => foldText(value, {matchDiacritics}));
    let fewest = Infinity;
    for (let start = folded.indexOf(search); start >= 0; start = folded.indexOf(search, start + 1)) {
      const insideWord = /[\p{L}\p{M}\p{N}]$/u.test(folded.slice(0, start)) || /^[\p{L}\p{M}\p{N}]/u.test(folded.slice(start + search.length));
      fewest = Math.min(fewest, folded.length - search.length + (insideWord ? 5 : 0));
    }
    return fewest;
  }
  const whole = lettersBesides(gloss, matchDiacritics);
  if (whole === Infinity) return undefined;
  if (whole === 0) return lettersBesides(gloss, true) === 0 ? 1 : 2;
  return 3 + Math.min(whole, ...gloss.split(/[,;\u060C\u061B\u3001\uFF0C\uFF1B]/).map(part => lettersBesides(part, matchDiacritics)));
}

/** The clause that toGridify() in morph-type-filter.ts emits */
function morphTypeFilter(clause: string): ((entry: IEntry) => boolean) | undefined {
  if (!/^\(MorphType=\w+(\|MorphType=\w+)*\)$/.test(clause)) return undefined;
  const kinds = clause.slice(1, -1).split('|').map(part => part.replace('MorphType=', ''));
  return entry => kinds.includes(entry.morphType);
}

// The clauses list-query.ts emits for "Entries missing...", with the backend's
// semantics: a nested collection clause matches when any sense/example lacks the thing.
const missingFilters: Record<string, (entry: IEntry) => boolean> = {
  'Senses=null': e => !e.senses.length,
  'Senses.SemanticDomains=null': e => e.senses.some(s => !s.semanticDomains?.length),
  'Senses.PartOfSpeechId=': e => e.senses.some(s => !s.partOfSpeechId),
  'Senses.ExampleSentences=null': e => e.senses.some(s => !s.exampleSentences?.some(hasSentence)),
  'Senses.ExampleSentences.Translations=null': e => e.senses.some(s => s.exampleSentences?.some(ex =>
    hasSentence(ex) && !ex.translations?.some(({text}) => hasSentence({sentence: text})))),
  'Senses.Pictures=null': e => e.senses.some(s => !s.pictures?.length),
  'PublishIn=null': e => !e.publishIn?.length,
};

export interface DemoReversalEntry {
  id: string;
  text?: string;
  senseIds?: string[];
  subentries?: DemoReversalEntry[];
}

/** The demo plays the role of the server; it mirrors the backend's 10 MB upload limit. */
const DEMO_FILE_SIZE_LIMIT = 10 * 1024 * 1024;

const complexFormTypes = entries
  .flatMap(entry => entry.complexFormTypes)
  .filter((value, index, all) => all.findIndex(v2 => v2.id === value.id) === index);

export const mockFwLiteConfig: IFwLiteConfig = {
  appVersion: 'dev',
  feedbackUrl: '',
  os: FwLitePlatform.Web,
  useDevAssets: true,
  devAssetsPort: 5173,
  edition: 0,
  updateCheckCondition: 0,
  updateCheckInterval: 0,
  offerMergingInCrdtProjects: true,
};

export const mockUpdateService: IUpdateService = {
  checkForUpdates(): Promise<IAvailableUpdate | undefined> {
    return Promise.resolve({
      supportsAutoUpdate: true,
      release: {
        version: '1.0.1',
        url: 'https://lexbox.org/fw-lite',
      }
    });
  },
  async applyUpdate(_update: IAvailableUpdate): Promise<UpdateResult> {
    await delay(2000);
    return Promise.resolve(UpdateResult.Success);
  },
  restartToApplyUpdate(): Promise<void> {
    return Promise.resolve();
  }
};

const mockJsEventListener: IJsEventListener = {
  nextEventsAsync: () => Promise.resolve([]),
  lastEvent: () => Promise.resolve(undefined)
};

const DEMO_USER = {authorId: 'demo-user', authorName: 'Demo user'};

/** Goes by the first character. The backends also know digraphs. */
function firstLetters(words: string[], ws: string): IEntryLetter[] {
  const initials = words.map(word => word.match(/^\p{L}/u)?.[0] ?? '');
  const lastLetter = initials.findLastIndex(initial => initial);
  const letters: IEntryLetter[] = [];
  initials.forEach((letter, index) => {
    const current = letters.at(-1);
    if (current && !letter && index < lastLetter) return;
    if (current && current.letter.localeCompare(letter, ws, {sensitivity: 'base'}) === 0) return;
    letters.push({letter, index});
  });
  return letters;
}

/** The demo has none, so it counts as local, unless a test has signed somebody in before it was opened. */
export function demoProjectData(): IProjectData | undefined {
  const lastUserId = sessionStorage.getItem('demo-user') ?? undefined;
  return lastUserId ? {name: projectName, code: projectName, id: 'demo', clientId: 'demo', role: UserProjectRole.Editor, lastUserId} : undefined;
}

export class InMemoryDemoApi implements IMiniLcmJsInvokable {
  #morphTypesService: MorphTypesService;
  #writingSystemService: WritingSystemService;
  #projectEventBus: ProjectEventBus;
  constructor(projectContext: ProjectContext, eventBus: EventBus) {
    this.#morphTypesService = new MorphTypesService(projectContext);
    this.#writingSystemService = new WritingSystemService(projectContext, this.#morphTypesService);
    this.#projectEventBus = new ProjectEventBus(projectContext, eventBus);

    // Trigger activating/loading lazy resources.
    // The fact that we need this "hack" might seem like lazy resources themselves are problematic,
    // but a MiniLCM API is supposed to be across a solid boundary and not indirectly relying on itself!
    // We're just doing it here for convenience and it's biting us a tad.
    void this.#morphTypesService.refetch();
    this.#writingSystemService.allWritingSystems();
  }

  public static setup(): InMemoryDemoApi {
    const projectContext = initProjectContext();
    const eventBus = useEventBus();
    const inMemoryLexboxApi = new InMemoryDemoApi(projectContext, eventBus);
    projectContext.setup({api: inMemoryLexboxApi, projectName: inMemoryLexboxApi.projectName, projectCode: inMemoryLexboxApi.projectName, projectType: 'crdt', projectData: demoProjectData()})
    initProjectStorage(projectContext.projectCode);
    window.lexbox.ServiceProvider.setService(DotnetService.FwLiteConfig, mockFwLiteConfig);
    let hasHardwareKeyboard = true;
    window.lexbox.ServiceProvider.setService(DotnetService.PlatformFeaturesService, {
      ...fallbackPlatformFeaturesService,
      hasHardwareKeyboard: () => Promise.resolve(hasHardwareKeyboard),
    });
    window.lexbox.ServiceProvider.setService(DotnetService.UpdateService, mockUpdateService);
    window.lexbox.ServiceProvider.setService(DotnetService.JsEventListener, mockJsEventListener);
    const customViewService = useCustomViewService();
    const writingSystemService = useWritingSystemService();
    window.__PLAYWRIGHT_UTILS__ = {
      demoApi: inMemoryLexboxApi,
      async setWrite(write: boolean) {
        inMemoryLexboxApi.setWrite(write);
        await projectContext.refetchFeatures();
      },
      async setAllomorphs(allomorphs: IAllomorph[], newType?: INewAllomorphType) {
        inMemoryLexboxApi.setAllomorphs(allomorphs, newType);
        await projectContext.refetchFeatures();
      },
      async setOpenWithFlex(openWithFlex: boolean) {
        inMemoryLexboxApi.setOpenWithFlex(openWithFlex);
        await projectContext.refetchFeatures();
      },
      /** Call before opening an entry */
      async removeAudio() {
        inMemoryLexboxApi.removeAudio();
        await writingSystemService.refetch();
      },
      async receiveAudio(audioWsId: string) {
        await inMemoryLexboxApi.turnOnAudio(audioWsId);
        inMemoryLexboxApi.#projectEventBus.notifyWritingSystemsChanged();
      },
      receiveLateEdits(edits: ILateEdits[]) {
        inMemoryLexboxApi.#projectEventBus.notifyLateEditsOfMerged(edits);
      },
      async setMerging(offer: boolean, undo = offer) {
        inMemoryLexboxApi.setMerging(offer, undo);
        await projectContext.refetchFeatures();
      },
      setHasHardwareKeyboard(value: boolean) {
        hasHardwareKeyboard = value;
        refreshPlatformFeatures();
      },
      addCustomView: (customView: ICustomView) => customViewService.add(customView),
      updateCustomView: (customView: ICustomView) => customViewService.update(customView),
      setHistoryService(historyService: IHistoryServiceJsInvokable, projectData?: IProjectData) {
        projectContext.setup({
          api: inMemoryLexboxApi,
          historyService,
          projectName: inMemoryLexboxApi.projectName,
          projectCode: inMemoryLexboxApi.projectName,
          projectType: 'crdt',
          projectData,
        });
      },
      async enableComments(userId = DEMO_USER.authorId) {
        inMemoryLexboxApi.enableComments(userId);
        const isLocalAuthor = userId.startsWith('anonymous:');
        projectContext.setup({
          api: inMemoryLexboxApi,
          projectName: inMemoryLexboxApi.projectName,
          projectCode: inMemoryLexboxApi.projectName,
          projectType: 'crdt',
          projectData: {
            name: inMemoryLexboxApi.projectName,
            code: inMemoryLexboxApi.projectName,
            id: 'demo',
            clientId: 'demo',
            role: UserProjectRole.Editor,
            lastUserId: isLocalAuthor ? undefined : userId,
            lastUserName: isLocalAuthor ? undefined : DEMO_USER.authorName,
          },
        });
        await projectContext.refetchFeatures();
      },
      setCustomFields(definitions: ICustomFieldDefinition[]) {
        inMemoryLexboxApi.setCustomFields(definitions);
        eventBus.notifyEvent({
          type: FwEventType.ProjectEvent,
          isGlobal: true,
          project: {name: inMemoryLexboxApi.projectName, dataFormat: ProjectDataFormat.Harmony},
          event: {type: FwEventType.CustomFieldsChanged, isGlobal: false} satisfies ICustomFieldsChangedEvent,
        } as IProjectEvent);
      },
      setProjectRole(role: UserProjectRole, lastUserId?: string) {
        // The demo has no project data (so it counts as local and manageable) until a test sets a role.
        projectContext.setup({
          api: inMemoryLexboxApi,
          projectName: inMemoryLexboxApi.projectName,
          projectCode: inMemoryLexboxApi.projectName,
          projectType: 'crdt',
          projectData: {name: inMemoryLexboxApi.projectName, code: inMemoryLexboxApi.projectName, id: 'demo', clientId: 'demo', role, lastUserId},
        });
      },
      async setSyncState(state: DemoSyncState) {
        const server = {id: 'demo-server', displayName: 'Demo server', authority: 'https://example.com'};
        projectContext.setup({
          api: inMemoryLexboxApi,
          projectName: inMemoryLexboxApi.projectName,
          projectCode: inMemoryLexboxApi.projectName,
          projectType: 'crdt',
          projectData: {
            name: inMemoryLexboxApi.projectName,
            code: inMemoryLexboxApi.projectName,
            id: 'demo',
            clientId: 'demo',
            role: UserProjectRole.Manager,
            serverId: state.hasNoServer ? undefined : server.id,
          },
          syncService: demoSyncService(state, server),
          server,
        });
        inMemoryLexboxApi.#sync = true;
        await projectContext.refetchFeatures();
        if (state.status) inMemoryLexboxApi.#projectEventBus.notifySync(state.status);
      },
    };

    window.lexbox.ServiceProvider.setService(DotnetService.CombinedProjectsService, {
      localProjects(): Promise<IProjectModel[]> {
        return Promise.resolve([]);
      },
      supportsFwData: function (): Promise<boolean> {
        return Promise.resolve(false);
      },
      remoteProjects: function (): Promise<IServerProjects[]> {
        return Promise.resolve([]);
      },
      serverProjects: function (serverId: string, _forceRefresh: boolean): Promise<IServerProjects> {
        const server = {
          authority: '',
          displayName: '',
          id: serverId,
        }
        return Promise.resolve({server, projects: [], canDownloadByCode: false, unreachable: false});
      },
      downloadProject: function (_project: IProjectModel): Promise<void> {
        return Promise.resolve();
      },
      downloadProjectByCode: function (_code, _server, _userRole): Promise<DownloadProjectByCodeResult> {
        return Promise.resolve(DownloadProjectByCodeResult.Success);
      },
      searchLanguages: function (query: string): Promise<ILanguageSuggestion[]> {
        return Promise.resolve(searchDemoLanguages(query));
      },
      createProject: function (): Promise<string> {
        return Promise.resolve('demo');
      },
      knownLexboxAccount: function (): Promise<IServerStatus | undefined> {
        return Promise.resolve(undefined);
      },
      createDemoProject: function (_name: string): Promise<void> {
        return Promise.resolve();
      },
      deleteProject: function (_code: string): Promise<void> {
        return Promise.resolve();
      },
      openFromFolder: function (_path: string): Promise<IOpenFromFolderResult> {
        return Promise.reject(new Error('Opening from a folder is not available in the demo'));
      },
      syncProjectWithFolder: function (_projectCode: string, _path: string): Promise<IFolderSyncSummary> {
        return Promise.reject(new Error('Folder sync is not available in the demo'));
      },
      uploadCrdtProject: function (_server, _code): Promise<void> {
        return Promise.resolve();
      }
    });
    return inMemoryLexboxApi;
  }

  getComplexFormTypes(): Promise<IComplexFormType[]> {
    return Promise.resolve(
      //*
      complexFormTypes
      /*/
      [
        {id: '13', name: {en: 'Compound'},},
        {id: '15', name: {en: 'Idiom'},}
      ]
      //*/
    );
  }

  getMorphTypes(): Promise<IMorphTypeWithEntryCount[]> {
    return Promise.resolve(morphTypes.map(morphType => ({
      morphType,
      entryCount: this._entries.filter(e => e.morphType === morphType.kind).length,
    })));
  }

  #partsOfSpeech: IPartOfSpeech[] = [...partsOfSpeech];

  getPartsOfSpeech(): Promise<IPartOfSpeech[]> {
    return Promise.resolve([...this.#partsOfSpeech]);
  }

  getSemanticDomains(): Promise<ISemanticDomain[]> {
    return Promise.resolve([
      {
        id: '36e8f1df-1798-4ae6-904d-600ca6eb4145',
        name: {en: 'Fruit'},
        abbreviation: {en: '1'},
        code: '1',
        description: {},
        ocmCodes: '',
        louwNidaCodes: '',
        predefined: false,
      },
      {
        id: 'Animal',
        name: {en: 'Animal'},
        abbreviation: {en: '2'},
        code: '2',
        description: {},
        ocmCodes: '',
        louwNidaCodes: '',
        predefined: false,
      },
    ]);
  }

  #write = true;
  #openWithFlex = false;
  /** Test-only: see setSyncState */
  #sync = false;
  #comments = false;
  #commentAuthor = DEMO_USER;

  enableComments(authorId: string) {
    this.#comments = true;
    this.#commentAuthor = {...DEMO_USER, authorId};
  }

  async getCommentAuthor(): Promise<ICommentAuthor | undefined> {
    const {authorId} = this.#commentAuthor;
    if (authorId.startsWith('anonymous:')) {
      const localName = await window.lexbox.ServiceProvider.getService(DotnetService.PreferencesService).get(PreferenceKey.LocalAuthorName);
      this.#commentAuthor = {authorId, authorName: localName ?? ''};
    }
    return {id: authorId, name: this.#commentAuthor.authorName, ownIds: [authorId]};
  }

  #offerMerging = true;
  #undoMerge = true;

  /** Test-only: a released app doesn't offer merging in every project, and FieldWorks projects can't undo it */
  setMerging(offer: boolean, undo: boolean) {
    this.#offerMerging = offer;
    this.#undoMerge = undo;
  }
  #allomorphs?: IAllomorph[];
  #newAllomorphType?: INewAllomorphType;

  /** Test-only: toggle the write feature exposed by {@link supportedFeatures}. */
  setWrite(write: boolean) {
    this.#write = write;
  }

  /** Test-only: toggle the "Open in FieldWorks" feature exposed by {@link supportedFeatures}. */
  setOpenWithFlex(openWithFlex: boolean) {
    this.#openWithFlex = openWithFlex;
  }

  /** Test-only: act like a FieldWorks project, where entries can have allomorphs. Set it before opening an entry. */
  setAllomorphs(allomorphs: IAllomorph[], newType?: INewAllomorphType) {
    this.#allomorphs = allomorphs;
    this.#newAllomorphType = newType;
  }

  getAllomorphs(entryId: string): Promise<IAllomorph[]> {
    if (!this.#allomorphs) return Promise.reject(new Error('Allomorphs are only supported by FieldWorks projects'));
    return Promise.resolve(this.#allomorphs.filter(a => a.entryId === entryId));
  }

  getNewAllomorphType(entryId: string): Promise<INewAllomorphType> {
    return Promise.resolve(this.#newAllomorphType ?? {morphType: this._entries.find(e => e.id === entryId)?.morphType});
  }

  addAllomorph(entryId: string, id: string, form: IMultiString, morphType: MorphTypeKind): Promise<IAllomorph> {
    const entry = this._entries.find(e => e.id === entryId);
    if (!this.#allomorphs || !entry) return Promise.reject(new Error('Can\'t add an allomorph'));
    const kind = [MorphTypeKind.Prefix, MorphTypeKind.Suffix].includes(morphType) ? AllomorphKind.Affix : AllomorphKind.Stem;
    const allomorph: IAllomorph = {id, entryId, isLexemeForm: false, form, morphType, kind, isAbstract: false, environments: []};
    this.#allomorphs = [...this.#allomorphs, allomorph];
    this.#projectEventBus.notifyEntryUpdated(entry);
    return Promise.resolve(allomorph);
  }

  supportedFeatures() {
    return Promise.resolve({
      write: this.#write,
      sync: this.#sync,
      fieldWorksSync: this.#sync,
      openWithFlex: this.#openWithFlex,
      audio: true,
      customViews: true,
      plugins: true,
      comments: this.#comments,
      commentWrite: this.#comments,
      mergeEntries: this.#write && this.#offerMerging,
      undoMergeEntries: this.#write && this.#offerMerging && this.#undoMerge,
      reviews: true,
      allomorphs: this.#allomorphs !== undefined,
    } satisfies IMiniLcmFeatures);
  }

  readonly projectName = projectName;

  private _commentThreads: ICommentThread[] = [];
  private _userComments: IUserComment[] = [];

  getCommentThreads(subjectType: SubjectType, subjectId: string, includeComments = false): Promise<ICommentThread[]> {
    return Promise.resolve(this._commentThreads
      .filter(thread => !thread.deletedAt && thread.subjectType === subjectType && thread.subjectId === subjectId)
      .map(thread => ({
        ...thread,
        comments: includeComments
          ? this._userComments.filter(comment => !comment.deletedAt && comment.commentThreadId === thread.id).map(comment => ({...comment}))
          : undefined,
      })));
  }

  getCommentThread(id: string): Promise<ICommentThread | undefined> {
    const thread = this._commentThreads.find(thread => thread.id === id && !thread.deletedAt);
    return Promise.resolve(thread ? {...thread} : undefined);
  }

  getUserComments(threadId: string): Promise<IUserComment[]> {
    return Promise.resolve(this._userComments
      .filter(comment => !comment.deletedAt && comment.commentThreadId === threadId)
      .map(comment => ({...comment})));
  }

  getUserComment(id: string): Promise<IUserComment | undefined> {
    const comment = this._userComments.find(comment => comment.id === id && !comment.deletedAt);
    return Promise.resolve(comment ? {...comment} : undefined);
  }

  #unreadCommentIds = new Set<string>();

  getUnreadComments(threadId?: string): Promise<IUserComment[]> {
    return Promise.resolve(this._userComments
      .filter(comment => !comment.deletedAt && this.#unreadCommentIds.has(comment.id) && (!threadId || comment.commentThreadId === threadId))
      .map(comment => ({...comment})));
  }

  async getUnreadCommentsForSubject(subjectType: SubjectType, subjectId: string): Promise<IUserComment[]> {
    const threadIds = (await this.getCommentThreads(subjectType, subjectId)).map(thread => thread.id);
    return (await this.getUnreadComments()).filter(comment => threadIds.includes(comment.commentThreadId));
  }

  /** Senses and examples that were deleted, or moved, by id, with the entry that had them. */
  #removed = new Map<string, {entryId: string, sense?: ISense, example?: IExampleSentence}>();

  #rememberParts(entry: IEntry): void {
    for (const sense of entry.senses) {
      this.#removed.set(sense.id, {entryId: entry.id, sense});
      for (const example of sense.exampleSentences) this.#removed.set(example.id, {entryId: entry.id, example});
    }
  }

  #entryIdOf({subjectId}: ICommentThread): string | undefined {
    const parts = (entry: IEntry) => [entry, ...entry.senses, ...entry.senses.flatMap(sense => sense.exampleSentences)];
    return this._entries.find(entry => parts(entry).some(({id}) => id === subjectId))?.id
      ?? this.#removed.get(subjectId)?.entryId;
  }

  async getEntryComments(entryId: string): Promise<IEntryComments> {
    const own = this._commentThreads.filter(thread => this.#entryIdOf(thread) === entryId);
    const threads = (await Promise.all(own.map(async thread =>
      (await this.getCommentThreads(thread.subjectType, thread.subjectId, true)).filter(({id}) => id === thread.id)))).flat();
    const existing = this._entries.find(({id}) => id === entryId)?.senses ?? [];
    const removed = [...new Set(threads.map(({subjectId}) => subjectId))]
      .filter(id => !existing.some(sense => sense.id === id || sense.exampleSentences.some(example => example.id === id)))
      .map(id => this.#removed.get(id));
    return {
      threads: threads.reverse(),
      deletedSenses: removed.flatMap(part => part?.sense ?? []),
      deletedExamples: removed.flatMap(part => part?.example ?? []),
    };
  }

  async getUnreadCommentsForEntry(entryId: string): Promise<IUserComment[]> {
    return (await this.getUnreadComments()).filter(comment => this.#isIn(comment, entryId));
  }

  #isIn(comment: IUserComment, entryId: string): boolean {
    return this._commentThreads.some(thread => thread.id === comment.commentThreadId && this.#entryIdOf(thread) === entryId);
  }

  async countUnreadComments(threadId?: string): Promise<number> {
    const unread = await this.getUnreadComments(threadId);
    if (threadId) return unread.length;
    const entryIds = this.#entryIdsOf(unread);
    return unread.filter(({commentThreadId}) => this._entries.some(({id}) => id === entryIds.get(commentThreadId))).length;
  }

  /** By thread. Finding one goes through all entries, so once and not for every entry. */
  #entryIdsOf(comments: IUserComment[]): Map<string, string | undefined> {
    const threadIds = new Set(comments.map(({commentThreadId}) => commentThreadId));
    return new Map(this._commentThreads.filter(({id}) => threadIds.has(id)).map(thread => [thread.id, this.#entryIdOf(thread)]));
  }

  #entryIdsWithUnreadComments(): Set<string | undefined> {
    const unread = this._userComments.filter(comment => !comment.deletedAt && this.#unreadCommentIds.has(comment.id));
    return new Set(this.#entryIdsOf(unread).values());
  }

  async createCommentThread(thread: ICommentThread, firstComment: IUserComment): Promise<ICommentThread> {
    await this.getCommentAuthor(); // the name may have just been entered
    const now = new Date().toISOString();
    const createdThread = {
      ...thread,
      authorId: thread.authorId ?? firstComment.authorId ?? this.#commentAuthor.authorId,
      authorName: thread.authorName ?? firstComment.authorName ?? this.#commentAuthor.authorName,
      createdAt: thread.createdAt || now,
      updatedAt: thread.updatedAt || now,
    };
    const createdComment = {
      ...this.#commentAuthor,
      ...firstComment,
      commentThreadId: createdThread.id,
      createdAt: firstComment.createdAt || now,
      updatedAt: firstComment.updatedAt || now,
    };
    this._commentThreads = [...this._commentThreads, createdThread];
    this._userComments = [...this._userComments, createdComment];
    return Promise.resolve({...createdThread});
  }

  async addUserComment(threadId: string, comment: IUserComment): Promise<IUserComment> {
    await this.getCommentAuthor();
    const now = new Date().toISOString();
    const createdComment = {
      ...this.#commentAuthor,
      ...comment,
      commentThreadId: threadId,
      createdAt: comment.createdAt || now,
      updatedAt: comment.updatedAt || now,
    };
    this._userComments = [...this._userComments, createdComment];
    this.touchCommentThread(threadId, now);
    return Promise.resolve({...createdComment});
  }

  editUserComment(commentId: string, text: string): Promise<IUserComment> {
    const now = new Date().toISOString();
    const index = this._userComments.findIndex(comment => comment.id === commentId);
    if (index === -1) throw new Error(`Comment ${commentId} not found`);

    const updatedComment = {...this._userComments[index], text, updatedAt: now};
    this._userComments = this._userComments.map((comment, i) => i === index ? updatedComment : comment);
    this.touchCommentThread(updatedComment.commentThreadId, now);
    return Promise.resolve({...updatedComment});
  }

  setCommentThreadStatus(threadId: string, status: ThreadStatus): Promise<ICommentThread> {
    const now = new Date().toISOString();
    const index = this._commentThreads.findIndex(thread => thread.id === threadId);
    if (index === -1) throw new Error(`Comment thread ${threadId} not found`);

    const updatedThread = {...this._commentThreads[index], status, updatedAt: now};
    this._commentThreads = this._commentThreads.map((thread, i) => i === index ? updatedThread : thread);
    return Promise.resolve({...updatedThread});
  }

  deleteUserComment(commentId: string): Promise<void> {
    const now = new Date().toISOString();
    this._userComments = this._userComments.map(comment => comment.id === commentId
      ? {...comment, deletedAt: now, updatedAt: now}
      : comment);
    return Promise.resolve();
  }

  deleteCommentThread(threadId: string): Promise<void> {
    const now = new Date().toISOString();
    this._commentThreads = this._commentThreads.map(thread => thread.id === threadId
      ? {...thread, deletedAt: now, updatedAt: now}
      : thread);
    this._userComments = this._userComments.map(comment => comment.commentThreadId === threadId
      ? {...comment, deletedAt: now, updatedAt: now}
      : comment);
    return Promise.resolve();
  }

  markCommentRead(commentId: string): Promise<void> {
    this.#unreadCommentIds.delete(commentId);
    this.#projectEventBus.notifyCommentsChanged(true);
    return Promise.resolve();
  }

  async markCommentThreadRead(threadId: string): Promise<void> {
    for (const comment of await this.getUserComments(threadId)) this.#unreadCommentIds.delete(comment.id);
    this.#projectEventBus.notifyCommentsChanged(true);
  }

  async markCommentThreadUnread(threadId: string): Promise<void> {
    for (const comment of await this.getUserComments(threadId)) this.#unreadCommentIds.add(comment.id);
    this.#projectEventBus.notifyCommentsChanged(true);
  }

  async markAllCommentsRead(): Promise<string[]> {
    const commentIds = (await this.getUnreadComments()).map(comment => comment.id);
    this.#unreadCommentIds.clear();
    this.#projectEventBus.notifyCommentsChanged();
    return commentIds;
  }

  markCommentsUnread(commentIds: string[]): Promise<void> {
    for (const id of commentIds) this.#unreadCommentIds.add(id);
    this.#projectEventBus.notifyCommentsChanged();
    return Promise.resolve();
  }

  readonly reviews = new DemoReviews();

  async getEntryWithReview(id: string): Promise<IEntryWithReview | undefined> {
    const review = this.reviews.get(id);
    const entry = await this.getEntry(id);
    return entry && {entry, review};
  }

  getEntryReviews(entryIds: string[]): Promise<IEntryReview[]> {
    return Promise.resolve(entryIds.map(id => this.reviews.get(id)));
  }

  hasReviewMarks(): Promise<boolean> {
    return Promise.resolve(this.reviews.hasMarks());
  }

  markReviewed(entries: ICheckedEntry[]): Promise<number> {
    const marked = entries.filter(({entryId, seen}) => this.reviews.mark(entryId, seen));
    this.#reviewsChanged(entries.map(({entryId}) => entryId));
    return Promise.resolve(marked.length);
  }

  removeReviewMark(entryId: string): Promise<void> {
    this.reviews.unmark(entryId);
    this.#reviewsChanged([entryId]);
    return Promise.resolve();
  }

  #reviewsChanged(entryIds: string[]) {
    entryIds.map(id => this._entries.find(e => e.id === id)).filter(e => !!e).forEach(entry => this.#projectEventBus.notifyEntryUpdated(entry));
  }

  /** Test-only: a change by somebody else that arrives with a sync */
  receiveChange(entryId: string, change: (entry: IEntry) => void, author = 'Ana', date?: Date) {
    const entry = this._entries.find(e => e.id === entryId)!;
    change(entry);
    this.reviews.addChange(entryId, author, date);
    this.#projectEventBus.notifyEntryUpdated(entry);
  }

  /** Test-only: marks by somebody else that arrive with a sync */
  receiveMarks(entryIds: string[], author = 'Ana', date?: Date) {
    entryIds.forEach(id => this.reviews.mark(id, this.reviews.get(id).seen, author, date));
    this.#reviewsChanged(entryIds);
  }

  /** Every change to a word goes through here */
  #changed(entry: IEntry) {
    this.reviews.addChange(entry.id);
    this.#projectEventBus.notifyEntryUpdated(entry);
  }

  private touchCommentThread(threadId: string, updatedAt: string): void {
    this._commentThreads = this._commentThreads.map(thread => thread.id === threadId ? {...thread, updatedAt} : thread);
  }

  private _customFields = demoCustomFieldDefinitions();

  getCustomFieldDefinitions(): Promise<ICustomFieldDefinition[]> {
    return Promise.resolve(JSON.parse(JSON.stringify(this._customFields)) as ICustomFieldDefinition[]);
  }

  /** As a sync would: the texts of a deleted field go with it */
  setCustomFields(definitions: ICustomFieldDefinition[]): void {
    const deleted = this._customFields.filter(field => !definitions.some(({id}) => id === field.id));
    this._customFields = definitions;
    for (const entry of this._entries) {
      const texts = withParts(entry).flatMap(object => object.customFields ? [object.customFields.texts] : []);
      if (!texts.some(t => deleted.some(({id}) => id in t))) continue;
      texts.forEach(t => deleted.forEach(({id}) => delete t[id]));
      this.#projectEventBus.notifyEntryUpdated(entry);
    }
  }

  /** The backend refuses the whole save too */
  private checkCustomFields(entry: IEntry): void {
    const unknown = withParts(entry).flatMap(object => Object.keys(object.customFields?.texts ?? {}))
      .find(id => !this._customFields.some(field => field.id === id));
    if (unknown) throw new Error(`There is no custom field ${unknown}. It may have been deleted in FieldWorks.`);
  }

  private _customViews: ICustomView[] = [{
    id: 'a1b2c3d4-e5f6-7890-abcd-ef1234567890',
    name: 'Portuguese and audio',
    base: ViewBase.FwLite,
    entryFields: [
      {fieldId: 'lexemeForm'},
    ],
    senseFields: [
      {fieldId: 'gloss'},
    ],
    exampleFields: [
      {fieldId: 'sentence'},
      {fieldId: 'translations'},
    ],
    analysis: [{wsId: 'pt'}],
    vernacular: [{wsId: 'seh-Zxxx-x-audio'}],
  }];

  getCustomViews(): Promise<ICustomView[]> {
    return Promise.resolve(JSON.parse(JSON.stringify(this._customViews)) as ICustomView[]);
  }

  getCustomView(id: string): Promise<ICustomView | undefined> {
    const found = this._customViews.find(v => v.id === id);
    return Promise.resolve(found ? (JSON.parse(JSON.stringify(found)) as ICustomView) : undefined);
  }

  // In the session storage, so that it's still there when a test opens the project again
  async getDefaultView(): Promise<string | undefined> {
    while (sessionStorage.getItem('demo-default-view-held')) await delay(50);
    return sessionStorage.getItem('demo-default-view') ?? undefined;
  }

  private _entries = entries;
  private _variantTypes = variantTypes;

  private _Entries(): IEntry[] {
    return JSON.parse(JSON.stringify(this._entries)) as IEntry[];
  }

  async getEntries(options: IQueryOptions | undefined): Promise<IEntry[]> {
    await delay(300);
    return this.queryEntries(undefined, options);
  }

  countEntries(query?: string, options?: IFilterQueryOptions): Promise<number> {
    const entries = this.getFilteredEntries(query, options);
    return Promise.resolve(Math.min(entries.length, options?.countLimit ?? Infinity));
  }

  async getEntryIndex(entryId: string, query?: string, options?: IIndexQueryOptions): Promise<number> {
    await delay(100);
    const entries = this.getFilteredSortedEntries(query, options);
    return entries.findIndex(e => e.id === entryId);
  }

  async getEntryLetters(query?: string, options?: IIndexQueryOptions): Promise<IEntryLetter[]> {
    await delay(100);
    if (options && options.order.field !== SortField.Headword) return [];
    const defaultWs = writingSystems.vernacular[0].wsId;
    const sortWs = pickWs(options?.order.writingSystem ?? defaultWs, defaultWs);
    const initials = this.getFilteredSortedEntries(query, options).map(entry =>
      entry.citationForm[sortWs] || entry.lexemeForm[sortWs] || '');
    return firstLetters(initials, sortWs);
  }

  async getGlossRows(query?: string, options?: IGlossRowOptions): Promise<IGlossRow[]> {
    await delay(300);
    const rows = this.sortedGlossRows(query, options);
    return options ? rows.slice(options.offset, options.offset + options.count) : rows;
  }

  async countGlossRows(query?: string, options?: IGlossRowOptions): Promise<IGlossRowCount> {
    await delay(100);
    const rows = this.sortedGlossRows(query, options);
    return {count: rows.length, withGloss: rows.filter(row => row.gloss).length};
  }

  async getGlossRowIndex(entryId: string, senseId?: string, query?: string, options?: IGlossRowOptions): Promise<number> {
    await delay(100);
    return this.sortedGlossRows(query, options).findIndex(row => row.entry.id === entryId && (!senseId || row.senseId === senseId));
  }

  async getGlossLetters(query?: string, options?: IGlossRowOptions): Promise<IEntryLetter[]> {
    await delay(100);
    const glosses = this.sortedGlossRows(query, options).map(row => row.gloss).filter(gloss => gloss);
    return firstLetters(glosses, pickWs(options?.writingSystem ?? 'default', writingSystems.analysis[0].wsId));
  }

  private sortedGlossRows(query?: string, options?: IGlossRowOptions): (IGlossRow & {gloss: string})[] {
    const ws = pickWs(options?.writingSystem ?? 'default', writingSystems.analysis[0].wsId);
    const entries = this._Entries();
    // each row filtered and searched as an entry with only its own sense
    const rows = entries.flatMap(entry => entry.senses.length ? entry.senses.map(sense => ({...entry, senses: [sense]})) : [entry]);
    // sorted by headword first, which the stable sort keeps for the same gloss
    return this.getFilteredSortedEntries(query, options && {
      ...options,
      order: {field: SortField.Headword, writingSystem: options.headwordWritingSystem, ascending: true},
    }, rows).map(({id, senses: [sense]}) => ({entry: entries.find(e => e.id === id)!, senseId: sense?.id, gloss: sense?.gloss[ws] ?? ''}))
      .sort((a, b) => Number(!a.gloss) - Number(!b.gloss) || a.gloss.localeCompare(b.gloss, ws));
  }

  getWordLetters(): Promise<IWordLetters[]> {
    return Promise.resolve(countLetters(this._entries));
  }

  getWritingSystems(): Promise<IWritingSystems> {
    return Promise.resolve(this.#writingSystems);
  }

  async searchEntries(query: string, options: IQueryOptions | undefined): Promise<IEntry[]> {
    await delay(300);
    return this.queryEntries(query, options);
  }

  private queryEntries(query?: string, options?: IQueryOptions): IEntry[] {
    const entries = this.getFilteredSortedEntries(query, options);
    if (!options) return entries;
    return entries.slice(options.offset, options.offset + options.count);
  }

  private filterEntries(entries: IEntry[], query: string, matchDiacritics = false, searchFields = ExtraSearchFields.None): IEntry[] {
    // the matcher the entry list highlights with, so the demo lists what the highlighting can show
    function matches(value: string) {
      return findTextMatches(value, query, {matchDiacritics}).length > 0;
    }
    const core = (entry: IEntry) =>
      [
        ...this.#writingSystemService.vernacular.map(ws => this.#writingSystemService.headword(entry, ws.wsId)),
        ...Object.values(entry.lexemeForm ?? {}),
        ...(this.#allomorphs ?? []).filter(a => a.entryId === entry.id).flatMap(a => Object.values(a.form)),
        ...entry.senses.flatMap(sense => [
          ...Object.values(sense.gloss ?? {}),
        ]),
      ].some(value => value && matches(value));
    if (!searchFields) return entries.filter(core);
    // the rule of MiniLcm SearchQuery.SupportsExtraFields: enough letters, combining marks not counted
    const supportsExtra = [...query.normalize('NFC')].filter(c => !/\p{Mn}/u.test(c)).length >= SearchQuery.MinExtraFieldsQueryLength;
    function rich(value: Record<string, IRichString> | undefined): string[] {
      return Object.values(value ?? {}).map(v => v.spans.map(span => span.text).join(''));
    }
    function inCustomFields(entry: IEntry): boolean {
      return withParts(entry).some(object => Object.values(object.customFields?.texts ?? {}).some(text => rich(text).some(matches)));
    }
    function extra(entry: IEntry): boolean {
      if (supportsExtra && searchFields & ExtraSearchFields.CustomFields && inCustomFields(entry)) return true;
      if (supportsExtra && searchFields & ExtraSearchFields.Notes && rich(entry.note).some(value => value && matches(value))) return true;
      return supportsExtra && entry.senses.some(sense => [
        ...(searchFields & ExtraSearchFields.Definition ? rich(sense.definition) : []),
        ...(searchFields & ExtraSearchFields.Examples ? sense.exampleSentences.flatMap(example => [...rich(example.sentence), ...example.translations.flatMap(translation => rich(translation.text))]) : []),
      ].some(value => value && matches(value)));
    }
    return searchFields & ExtraSearchFields.ExcludeCoreMatches
      ? entries.filter(entry => extra(entry) && !core(entry))
      : entries.filter(entry => core(entry) || extra(entry));
  }

  /** The order of "Best match" in the backend, lowest first: the word, its other forms, glosses, definitions, other fields */
  private searchRank(entry: IEntry, query: string, sortWs: string, matchDiacritics?: boolean): number {
    const inHeadword = headwordMatchRank(this.#writingSystemService.headword(entry, sortWs), query, matchDiacritics);
    if (inHeadword < 5) return inHeadword;
    function matches(value: string): boolean {
      return findTextMatches(value, query, {matchDiacritics}).length > 0;
    }
    if ([...Object.values(entry.lexemeForm), ...Object.values(entry.citationForm)].some(matches)) return 5;
    const glosses = entry.senses.flatMap(sense => Object.values(sense.gloss).map(gloss => glossMatchRank(gloss, query, matchDiacritics) ?? Infinity));
    const inGloss = Math.min(...glosses);
    if (inGloss < Infinity) return 5 + inGloss;
    const inDefinition = entry.senses.some(sense => Object.values(sense.definition).some(text => matches(text.spans.map(span => span.text).join(''))));
    return inDefinition ? Number.MAX_SAFE_INTEGER - 1 : Number.MAX_SAFE_INTEGER;
  }

  private getFilteredSortedEntries(query?: string, options?: Omit<IQueryOptions, 'count' | 'offset'>, from?: IEntry[]): IEntry[] {
    const entries = this.getFilteredEntries(query, options, from);
    const defaultWs = writingSystems.vernacular[0].wsId;
    const sortWs = pickWs(options?.order?.writingSystem ?? defaultWs, defaultWs);
    const ascending = options?.order?.ascending ?? true;
    const stem = morphTypes.find(m => m.kind === MorphTypeKind.Stem)!;
    const search = options?.order?.field === SortField.SearchRelevance ? query?.trim() : undefined;
    const ranks = search && new Map(entries.map(entry =>
      [entry, this.searchRank(entry, search, sortWs, options?.matchDiacritics)]));
    return entries
      .sort((e1, e2) => {
        // morph-tokens should not be included when sorting
        const v1 = e1.citationForm[sortWs] || e1.lexemeForm[sortWs];
        const v2 = e2.citationForm[sortWs] || e2.lexemeForm[sortWs];
        if (!v2) return -1;
        if (!v1) return 1;
        let compare = v1.localeCompare(v2, sortWs);
        if (compare === 0) {
          const m1 = (morphTypes.find(m => m.kind === e1.morphType) ?? stem);
          const m2 = (morphTypes.find(m => m.kind === e2.morphType) ?? stem);
          compare = m1.secondaryOrder - m2.secondaryOrder;
        }
        if (compare === 0) compare = e1.id.localeCompare(e2.id);
        if (ranks) compare = ranks.get(e1)! - ranks.get(e2)! || v1.length - v2.length || compare;
        return ascending ? compare : -compare;
      });
  }

  private getFilteredEntries(query?: string, options?: IFilterQueryOptions, entries = this._Entries()): IEntry[] {
    // like the backend: a space before or after the search text is not part of it
    query = query?.trim();
    if (query) entries = this.filterEntries(entries, query, options?.matchDiacritics, options?.searchFields);
    if (!options) return entries;
    if (options.needsReview) entries = entries.filter(entry => this.reviews.get(entry.id).state !== ReviewState.Reviewed);

    const defaultWs = writingSystems.vernacular[0].wsId;
    if (options.exemplar?.value) {
      const lowerExemplar = options.exemplar.value.toLowerCase();
      const exemplarWs = pickWs(options.exemplar.writingSystem, defaultWs);
      entries = entries.filter(entry =>
        (entry.citationForm[exemplarWs] ?? entry.lexemeForm[exemplarWs] ?? '')
          ?.toLocaleLowerCase()
          ?.startsWith(lowerExemplar));
    }
    const gridifyFilter = options.filter?.gridifyFilter;
    if (gridifyFilter) {
      // Only these clauses are emulated; others are ignored.
      for (const clause of splitClauses(gridifyFilter)) {
        const unread = clause === 'UnreadComments!=null' && this.#entryIdsWithUnreadComments();
        const matches = unread ? (entry: IEntry) => unread.has(entry.id) : missingFilters[clause] ?? morphTypeFilter(clause) ?? demoFieldFilter(clause, missingFilters);
        if (matches) entries = entries.filter(matches);
      }
    }
    return entries;
  }

  /** By index writing system. Empty, as in most projects, until a test sets some. */
  #reversalIndexes: Record<string, DemoReversalEntry[]> = {};

  /** Test-only, and tells the app like a sync does. A sync without Lexbox only tells that entries changed. */
  setReversalIndexes(indexes: Record<string, DemoReversalEntry[]>, from: 'lexbox' | 'another device' = 'lexbox') {
    this.#reversalIndexes = indexes;
    if (from === 'lexbox') this.#projectEventBus.notifySynced();
    else this.#projectEventBus.notifyEntriesChanged();
  }

  getReversalIndexes(): Promise<IReversalIndex[]> {
    function count(entries: DemoReversalEntry[]): number {
      return entries.reduce((sum, e) => sum + 1 + count(e.subentries ?? []), 0);
    }
    return Promise.resolve(Object.entries(this.#reversalIndexes)
      .map(([writingSystem, entries]) => ({writingSystem, entryCount: count(entries)}))
      .filter(index => index.entryCount));
  }

  async findReversalEntries(writingSystem: string, query: string, matchDiacritics: boolean): Promise<string[]> {
    await delay(100);
    const search = foldText(query.trim(), {matchDiacritics});
    function matches(entry: DemoReversalEntry): boolean {
      return foldText(entry.text ?? '', {matchDiacritics}).includes(search) || !!entry.subentries?.some(matches);
    }
    return (this.#reversalIndexes[writingSystem] ?? []).filter(matches)
      .sort((a, b) => Number(!a.text) - Number(!b.text) || (a.text ?? '').localeCompare(b.text ?? '', writingSystem))
      .map(entry => entry.id);
  }

  async getReversalIndexRows(writingSystem: string, ids: string[]): Promise<IReversalIndexRow[]> {
    await delay(100);
    const byId = new Map((this.#reversalIndexes[writingSystem] ?? []).map(entry => [entry.id, entry]));
    return ids.map(id => byId.get(id)).filter(entry => !!entry).map(entry => this.#toReversalRow(entry));
  }

  #toReversalRow({id, text, senseIds = [], subentries = []}: DemoReversalEntry): IReversalIndexRow {
    const words = senseIds.flatMap(senseId => this._entries.flatMap(entry => entry.senses.filter(sense => sense.id === senseId).map(sense => ({
      entryId: entry.id,
      senseId,
      lexemeForm: entry.lexemeForm,
      citationForm: entry.citationForm,
      morphType: entry.morphType,
      homographNumber: entry.homographNumber,
      gloss: sense.gloss,
      definition: sense.definition,
    }))));
    return {id, text, words, subentries: subentries.map(subentry => this.#toReversalRow(subentry))};
  }

  async getEntriesByIds(ids: string[]): Promise<IEntry[]> {
    await delay(300);
    const entries = [...new Set(ids)].map(id => this._entries.find(e => e.id === id)).filter(e => !!e);
    return JSON.parse(JSON.stringify(entries)) as IEntry[];
  }

  async getEntryOutlines(offset: number, count: number): Promise<IEntryOutline[]> {
    await delay(100);
    return copy(this._entries.toSorted((a, b) => a.id < b.id ? -1 : 1).slice(offset, offset + count)
      .map(({id, lexemeForm, citationForm, morphType, senses}) => ({id, lexemeForm, citationForm, morphType, senses: senses.map(({gloss, partOfSpeechId}) => ({gloss, partOfSpeechId}))})));
  }

  async getEntry(guid: string): Promise<IEntry | undefined> {
    const entry = this._entries.find(e => e.id === guid);
    await delay(300);
    // like the backends: a deleted entry is no error
    if (!entry) return undefined;
    return JSON.parse(JSON.stringify(entry)) as IEntry;
  }

  async createEntry(entry: IEntry, options: ICreateEntryOptions): Promise<IEntry> {
    if (options.autoAddMainPublication) {
      const main = (await this.getPublications()).find(p => p.isMain);
      if (main && !entry.publishIn.some(p => p.id === main.id)) entry.publishIn.push(main);
    }
    this._entries.push(entry);
    this.#changed(entry);
    return entry;
  }

  async updateEntry(before: IEntry, after: IEntry): Promise<IEntry> {
    this.checkCustomFields(after);
    const index = this._entries.findIndex(e => e.id === after.id);
    if (index < 0) return Promise.reject(new Error(`Entry ${after.id} not found`));
    this.#rememberParts(this._entries[index]);
    const saved = applyEdit(before, after, this._entries[index]);
    this.#replaced.set(after.id, this._entries[index]);
    this._entries.splice(index, 1, saved);
    this.#updateVariantsOfOtherEntries(saved);
    this.#changed(saved);
    return Promise.resolve(saved);
  }

  updateEntryIfUnchanged(before: IEntry, after: IEntry): Promise<IEntry | undefined> {
    const current = this._entries.find(e => e.id === after.id);
    if (!current) return this.updateEntry(before, after);
    const {merged, conflicts} = mergeEdit(before, after, current);
    return conflicts.some(({deleted}) => !deleted) ? Promise.resolve(undefined) : this.updateEntry(current, merged);
  }

  /** What the last save of each entry replaced */
  #replaced = new Map<string, IEntry>();

  async updateEntryOverNewer(before: IEntry, after: IEntry): Promise<ISavedOver> {
    const saved = await this.updateEntry(before, after);
    const replaced = this.#replaced.get(after.id);
    const isNewer = !!replaced && mergeEdit(before, after, replaced).conflicts.some(({deleted}) => !deleted);
    return {saved, replaced: isNewer ? replaced : undefined};
  }

  /** A variant link is on both entries */
  #updateVariantsOfOtherEntries(entry: IEntry) {
    for (const other of this._entries) {
      if (other.id === entry.id) continue;
      other.variants = this.#withLinksOf(other.variants, v => v.variantEntryId === entry.id, entry.variantOf.filter(v => v.mainEntryId === other.id));
      other.variantOf = this.#withLinksOf(other.variantOf, v => v.mainEntryId === entry.id, entry.variants.filter(v => v.variantEntryId === other.id));
    }
  }

  #withLinksOf(links: IVariant[], isOfEntry: (link: IVariant) => boolean, current: IVariant[]): IVariant[] {
    return [...links.filter(link => !isOfEntry(link)), ...current];
  }

  createSense(entryGuid: string, sense: ISense): Promise<ISense> {
    const entry = this._entries.find(e => e.id === entryGuid);
    if (!entry) throw new Error(`Entry ${entryGuid} not found`);
    entry.senses.push(sense);
    this.#changed(entry);
    return Promise.resolve(sense);
  }

  createExampleSentence(entryGuid: string, senseGuid: string, exampleSentence: IExampleSentence): Promise<IExampleSentence> {
    const entry = this._entries.find(e => e.id === entryGuid);
    if (!entry) throw new Error(`Entry ${entryGuid} not found`);
    const sense = entry.senses.find(s => s.id === senseGuid);
    if (!sense) throw new Error(`Sense ${senseGuid} not found`);
    sense.exampleSentences.push(exampleSentence);
    this.#changed(entry);
    return Promise.resolve(exampleSentence);
  }

  async deleteEntryIfUnchanged(seen: IEntry): Promise<boolean> {
    const current = this._entries.find(e => e.id === seen.id);
    if (current && !same(seen, current)) return false;
    await this.deleteEntry(seen.id);
    return true;
  }

  deleteEntry(guid: string): Promise<void> {
    const entryIndex = this._entries.findIndex(e => e.id === guid);
    if (entryIndex >= 0) {
      this.#rememberParts(this._entries[entryIndex]);
      this._entries.splice(entryIndex, 1);
      this.#projectEventBus.notifyEntryDeleted(guid);
    }
    return Promise.resolve();
  }

  #merges = new Map<string, DemoMerge>();

  mergeEntries(source: IEntry, target: IEntry, result: IEntry, combinedSenses: Record<string, string>): Promise<IEntry> {
    const merge = mergeDemoEntries(this._entries, source.id, target.id, result, combinedSenses);
    this.#merges.set(source.id, merge);
    this.#replaceEntries(merge.after, [source.id]);
    return Promise.resolve(copy(merge.after.find(e => e.id === target.id)!) as IEntry);
  }

  /** Unlike the real one, it also takes back what was edited since */
  undoMergeEntries(mergedEntryId: string): Promise<IEntry[]> {
    const merge = this.#merges.get(mergedEntryId);
    if (!merge) return Promise.reject(new Error(`Entry ${mergedEntryId} was not merged`));
    this.#merges.delete(mergedEntryId);
    this.#replaceEntries(merge.before, []);
    return Promise.resolve(copy(merge.before) as IEntry[]);
  }

  getMergedInto(entryId: string): Promise<string | undefined> {
    let into = this.#merges.get(entryId)?.intoId;
    while (into && this.#merges.has(into)) into = this.#merges.get(into)!.intoId;
    return Promise.resolve(into);
  }

  /** The demo has no history, so nothing asks */
  getMergeCommit(): Promise<string | undefined> {
    return Promise.resolve(undefined);
  }

  isMergeSynced(): Promise<boolean> {
    return Promise.resolve(false);
  }

  #replaceEntries(entries: IEntry[], deletedIds: string[]) {
    const ids = new Set([...entries.map(e => e.id), ...deletedIds]);
    // The same array: others hold it
    this._entries.splice(0, this._entries.length, ...this._entries.filter(e => !ids.has(e.id)), ...copy(entries) as IEntry[]);
    entries.forEach(entry => this.#projectEventBus.notifyEntryUpdated(entry));
    deletedIds.forEach(id => this.#projectEventBus.notifyEntryDeleted(id));
  }

  deleteSense(entryGuid: string, senseGuid: string): Promise<void> {
    const entry = this._entries.find(e => e.id === entryGuid)!;
    this.#rememberParts(entry);
    entry.senses.splice(entry.senses.findIndex(s => s.id === senseGuid), 1);
    this.#changed(entry);
    return Promise.resolve();
  }

  deleteExampleSentence(entryGuid: string, senseGuid: string, exampleSentenceGuid: string): Promise<void> {
    const entry = this._entries.find(e => e.id === entryGuid)!;
    const sense = entry.senses.find(s => s.id === senseGuid)!;
    this.#rememberParts(entry);
    sense.exampleSentences.splice(sense.exampleSentences.findIndex(es => es.id === exampleSentenceGuid), 1);
    this.#changed(entry);
    return Promise.resolve();
  }

  createPicture(entryGuid: string, senseGuid: string, picture: IPicture): Promise<IPicture> {
    const entry = this._entries.find(e => e.id === entryGuid);
    if (!entry) throw new Error(`Entry ${entryGuid} not found`);
    const sense = entry.senses.find(s => s.id === senseGuid);
    if (!sense) throw new Error(`Sense ${senseGuid} not found`);
    sense.pictures = [...sense.pictures, picture];
    this.#changed(entry);
    return Promise.resolve(picture);
  }

  updatePicture(entryGuid: string, senseGuid: string, _before: IPicture, after: IPicture): Promise<IPicture> {
    const entry = this._entries.find(e => e.id === entryGuid);
    if (!entry) throw new Error(`Entry ${entryGuid} not found`);
    const sense = entry.senses.find(s => s.id === senseGuid);
    if (!sense) throw new Error(`Sense ${senseGuid} not found`);
    const index = (sense.pictures ?? []).findIndex(p => p.id === after.id);
    if (index === -1) throw new Error(`Picture ${after.id} not found`);
    sense.pictures.splice(index, 1, after);
    this.#changed(entry);
    return Promise.resolve(after);
  }

  deletePicture(entryGuid: string, senseGuid: string, pictureGuid: string): Promise<void> {
    const entry = this._entries.find(e => e.id === entryGuid);
    if (!entry) throw new Error(`Entry ${entryGuid} not found`);
    const sense = entry.senses.find(s => s.id === senseGuid);
    if (!sense) throw new Error(`Sense ${senseGuid} not found`);
    sense.pictures = (sense.pictures ?? []).filter(p => p.id !== pictureGuid);
    this.#changed(entry);
    return Promise.resolve();
  }

  movePicture(entryGuid: string, senseGuid: string, pictureGuid: string, previousPictureGuid: string, nextPictureGuid: string): Promise<void> {
    const entry = this._entries.find(e => e.id === entryGuid);
    if (!entry) throw new Error(`Entry ${entryGuid} not found`);
    const sense = entry.senses.find(s => s.id === senseGuid);
    if (!sense) throw new Error(`Sense ${senseGuid} not found`);
    const pictures = [...(sense.pictures ?? [])];
    const from = pictures.findIndex(p => p.id === pictureGuid);
    if (from === -1) throw new Error(`Picture ${pictureGuid} not found`);
    const [moved] = pictures.splice(from, 1);
    // Insert after the previous picture if given, else before the next, else at the end.
    const prevIdx = previousPictureGuid ? pictures.findIndex(p => p.id === previousPictureGuid) : -1;
    const nextIdx = nextPictureGuid ? pictures.findIndex(p => p.id === nextPictureGuid) : -1;
    const insertAt = prevIdx !== -1 ? prevIdx + 1 : nextIdx !== -1 ? nextIdx : pictures.length;
    pictures.splice(insertAt, 0, moved);
    sense.pictures = pictures;
    this.#changed(entry);
    return Promise.resolve();
  }

  #writingSystems: IWritingSystems = {...writingSystems};

  /** Test-only: a project that was set up without audio. */
  removeAudio() {
    this.#writingSystems = {...writingSystems, vernacular: writingSystems.vernacular.filter(ws => !ws.isAudio)};
  }

  /** Simpler than the backend: the demo has no unlisted languages. */
  getMissingAudioWritingSystems(): Promise<IWritingSystem[]> {
    const {vernacular} = this.#writingSystems;
    const language = (ws: IWritingSystem) => ws.wsId.split('-')[0];
    const withAudio = vernacular.filter(ws => ws.isAudio).map(language);
    return Promise.resolve(vernacular
      .filter((ws, i) => !withAudio.includes(language(ws)) && vernacular.findIndex(other => language(other) === language(ws)) === i)
      .map(ws => ({...ws, id: `${language(ws)}-Zxxx-x-audio`, wsId: `${language(ws)}-Zxxx-x-audio`, isAudio: true, exemplars: []})));
  }

  async turnOnAudio(audioWsId: string): Promise<IWritingSystem> {
    const audio = (await this.getMissingAudioWritingSystems()).find(ws => ws.wsId === audioWsId);
    if (!audio) throw new Error(`${audioWsId} can't be added`);
    const vernacular = [...this.#writingSystems.vernacular];
    vernacular.splice(vernacular.findIndex(ws => ws.wsId.split('-')[0] === audioWsId.split('-')[0]) + 1, 0, audio);
    this.#writingSystems = {...this.#writingSystems, vernacular};
    return audio;
  }

  createWritingSystem(_type: WritingSystemType, _writingSystem: IWritingSystem): Promise<IWritingSystem> {
    throw new Error('Method not implemented.');
  }

  getComplexFormType(_id: string): Promise<IComplexFormType> {
    throw new Error('Method not implemented.');
  }

  getSense(_entryId: string, _id: string): Promise<ISense> {
    throw new Error('Method not implemented.');
  }

  getPartOfSpeech(_id: string): Promise<IPartOfSpeech> {
    throw new Error('Method not implemented.');
  }

  getSemanticDomain(_id: string): Promise<ISemanticDomain> {
    throw new Error('Method not implemented.');
  }

  getExampleSentence(_entryId: string, _senseId: string, _id: string): Promise<IExampleSentence> {
    throw new Error('Method not implemented.');
  }

  updateWritingSystem(_before: IWritingSystem, _after: IWritingSystem): Promise<IWritingSystem> {
    throw new Error('Method not implemented.');
  }

  createPartOfSpeech(partOfSpeech: IPartOfSpeech): Promise<IPartOfSpeech> {
    const created: IPartOfSpeech = JSON.parse(JSON.stringify(partOfSpeech)) as IPartOfSpeech;
    if (!this.#partsOfSpeech.some(pos => pos.id === created.id)) this.#partsOfSpeech.push(created);
    return Promise.resolve(created);
  }

  updatePartOfSpeech(_before: IPartOfSpeech, after: IPartOfSpeech): Promise<IPartOfSpeech> {
    const updated: IPartOfSpeech = JSON.parse(JSON.stringify(after)) as IPartOfSpeech;
    this.#partsOfSpeech = this.#partsOfSpeech.map(pos => pos.id === updated.id ? updated : pos);
    return Promise.resolve(updated);
  }

  deletePartOfSpeech(_id: string): Promise<void> {
    throw new Error('Method not implemented.');
  }

  createSemanticDomain(_semanticDomain: ISemanticDomain): Promise<ISemanticDomain> {
    throw new Error('Method not implemented.');
  }

  updateSemanticDomain(_before: ISemanticDomain, _after: ISemanticDomain): Promise<ISemanticDomain> {
    throw new Error('Method not implemented.');
  }

  deleteSemanticDomain(_id: string): Promise<void> {
    throw new Error('Method not implemented.');
  }

  getVariantTypes(): Promise<IVariantType[]> {
    return Promise.resolve([...this._variantTypes]);
  }

  createVariantType(variantType: IVariantType): Promise<IVariantType> {
    const existing = this._variantTypes.find(t => t.id === variantType.id);
    if (existing) return Promise.resolve(existing);
    this._variantTypes = [...this._variantTypes, variantType];
    return Promise.resolve(variantType);
  }

  createComplexFormType(_complexFormType: IComplexFormType): Promise<IComplexFormType> {
    throw new Error('Method not implemented.');
  }

  updateComplexFormType(_before: IComplexFormType, _after: IComplexFormType): Promise<IComplexFormType> {
    throw new Error('Method not implemented.');
  }

  deleteComplexFormType(_id: string): Promise<void> {
    throw new Error('Method not implemented.');
  }

  createCustomView(customView: ICustomView): Promise<ICustomView> {
    const created = JSON.parse(JSON.stringify(customView)) as ICustomView
    this._customViews = [...this._customViews, created];
    return Promise.resolve(created);
  }

  updateCustomView(_customView: ICustomView): Promise<ICustomView> {
    const index = this._customViews.findIndex(v => v.id === _customView.id);
    if (index === -1) throw new Error(`Custom view ${_customView.id} not found`);
    const updated = JSON.parse(JSON.stringify(_customView)) as ICustomView;
    this._customViews = this._customViews.map((v, i) => i === index ? updated : v);
    return Promise.resolve(updated);
  }

  deleteCustomView(_id: string): Promise<void> {
    this._customViews = this._customViews.filter(v => v.id !== _id);
    return Promise.resolve();
  }

  setDefaultView(viewId: string | undefined): Promise<void> {
    if (viewId) sessionStorage.setItem('demo-default-view', viewId);
    else sessionStorage.removeItem('demo-default-view');
    return Promise.resolve();
  }

  private _plugins: IPlugin[] = [];
  // Plugin HTML lives in "media files" (mediaUri -> bytes), mirroring how real projects store it.
  private _files = new Map<string, Uint8Array>();
  private _seedPlugins?: Promise<void>;

  private storeFile(bytes: Uint8Array): string {
    const mediaUri = `sil-media://demo/${crypto.randomUUID()}`;
    this._files.set(mediaUri, bytes);
    return mediaUri;
  }

  private seedPlugins(): Promise<void> {
    return this._seedPlugins ??= (async () => {
      const seeds: {id: string; key: string}[] = [
        {id: 'f47ac10b-58cc-4372-a567-0e02b2c3d479', key: 'dictionary-stats'},
        {id: 'b3d4e5f6-a7b8-4c9d-8e1f-2a3b4c5d6e7f', key: 'lexicon-galaxy'},
      ];
      for (const seed of seeds) {
        const example = examplePlugins.find(p => p.key === seed.key);
        if (!example) continue;
        const html = await example.loadHtml();
        const bytes = new TextEncoder().encode(html);
        const manifest = parsePluginManifest(html);
        this._plugins.push({
          id: seed.id,
          name: example.name,
          description: example.description,
          mediaUri: this.storeFile(bytes),
          fileSize: bytes.byteLength,
          permissions: manifest.permissions,
          contexts: manifest.contexts,
          requires: manifest.requires,
        });
      }
    })();
  }

  async getPlugins(): Promise<IPlugin[]> {
    await this.seedPlugins();
    return this._plugins.map(plugin => ({...plugin}));
  }

  async getPlugin(id: string): Promise<IPlugin | null> {
    await this.seedPlugins();
    const found = this._plugins.find(plugin => plugin.id === id) ?? null;
    return found ? {...found} : null;
  }

  createPlugin(plugin: IPlugin): Promise<IPlugin> {
    const created = {...plugin, id: plugin.id || crypto.randomUUID()};
    this._plugins = [...this._plugins, created];
    return Promise.resolve({...created});
  }

  updatePlugin(plugin: IPlugin): Promise<IPlugin> {
    const index = this._plugins.findIndex(existing => existing.id === plugin.id);
    if (index === -1) throw new Error(`Plugin ${plugin.id} not found`);
    const updated = {...plugin};
    this._plugins = this._plugins.map((existing, i) => i === index ? updated : existing);
    return Promise.resolve({...updated});
  }

  deletePlugin(id: string): Promise<void> {
    this._plugins = this._plugins.filter(plugin => plugin.id !== id);
    return Promise.resolve();
  }

  createComplexFormComponent(_complexFormComponent: IComplexFormComponent): Promise<IComplexFormComponent> {
    throw new Error('Method not implemented.');
  }

  deleteComplexFormComponent(_complexFormComponent: IComplexFormComponent): Promise<void> {
    throw new Error('Method not implemented.');
  }

  addComplexFormType(_entryId: string, _complexFormTypeId: string): Promise<void> {
    throw new Error('Method not implemented.');
  }

  removeComplexFormType(_entryId: string, _complexFormTypeId: string): Promise<void> {
    throw new Error('Method not implemented.');
  }

  updateSense(_entryId: string, _before: ISense, _after: ISense): Promise<ISense> {
    const entry = this._entries.find(e => e.id == _entryId);
    if (!entry) throw new Error(`Entry ${_entryId} not found`);
    const index = entry.senses.findIndex(s => s.id == _before.id);
    if (index == -1) throw new Error(`Sense ${_before.id} not found`);
    entry.senses.splice(index, 1, _after);
    this.#changed(entry);
    return Promise.resolve(_after);
  }

  addSemanticDomainToSense(senseId: string, semanticDomain: ISemanticDomain): Promise<void> {
    const entry = this._entries.find(e => e.senses.some(s => s.id === senseId));
    const sense = entry?.senses.find(s => s.id === senseId);
    if (!entry || !sense) throw new Error(`Sense ${senseId} not found`);
    sense.semanticDomains = [...(sense.semanticDomains ?? []), semanticDomain];
    this.#projectEventBus.notifyEntryUpdated(entry);
    return Promise.resolve();
  }

  removeSemanticDomainFromSense(_senseId: string, _semanticDomainId: string): Promise<void> {
    throw new Error('Method not implemented.');
  }

  updateExampleSentence(_entryId: string, _senseId: string, _before: IExampleSentence, _after: IExampleSentence): Promise<IExampleSentence> {
    const entry = this._entries.find(e => e.id == _entryId);
    if (!entry) throw new Error(`Entry ${_entryId} not found`);
    const sense = entry.senses.find(s => s.id == _senseId);
    if (!sense) throw new Error(`Sense ${_senseId} not found`);
    const index = sense.exampleSentences.findIndex(es => es.id == _before.id);
    if (index == -1) throw new Error(`ExampleSentence ${_before.id} not found`);
    sense.exampleSentences.splice(index, 1, _after);
    this.#changed(entry);
    return Promise.resolve(_after);
  }

  getPublications(): Promise<IPublication[]> {
    return Promise.resolve([
      {id: '1', name: {en: 'Main Dictionary'}, isMain: true, deletedAt: undefined},
      {id: '2', name: {en: 'School Dictionary'}, isMain: false, deletedAt: undefined},
    ]);
  }

  dispose(): Promise<void> {
    throw new Error('Method not implemented.');
  }

  // Files uploaded during the demo session (e.g. via the "+ Picture" button), keyed by the
  // mediaUri handed back from saveFile. Lets the demo round-trip an upload without a backend.
  #uploadedFiles = new Map<string, Blob>();
  // Maps an already-uploaded filename to its mediaUri. Like the real backend, a re-upload is only
  // treated as the same file when both the name and the content match.
  #uploadedFilenames = new Map<string, string>();
  // Pre-seeded demo pictures that have been "downloaded" from the (simulated) remote media service,
  // so a later local-only request returns them instead of NotFound — mirroring how a synced project
  // fetches images on demand.
  #downloadedRemoteFiles = new Set<string>();

  async getFileStream(mediaUri: string, downloadIfMissing: boolean): Promise<IReadFileResponseJs> {
    // Seeded plugin HTML is stored here, not in the upload maps.
    await this.seedPlugins();
    const pluginBytes = this._files.get(mediaUri);
    if (pluginBytes) {
      return {
        result: ReadFileResult.Success,
        stream: {
          stream: () => Promise.resolve(new Response(pluginBytes.slice() as BodyInit).body!),
          arrayBuffer: () => Promise.resolve(pluginBytes.slice().buffer),
        },
      };
    }
    const uploaded = this.#uploadedFiles.get(mediaUri);
    if (uploaded) {
      return Promise.resolve({
        result: ReadFileResult.Success,
        fileName: mediaUri.split('/').pop() ?? 'demo-upload',
        stream: {
          stream: () => Promise.resolve(uploaded.stream()),
          arrayBuffer: () => uploaded.arrayBuffer(),
        },
      });
    }
    const svg = demoPictureSvgs[mediaUri];
    if (!svg) return Promise.resolve({result: ReadFileResult.NotFound});
    if (!this.#downloadedRemoteFiles.has(mediaUri)) {
      if (!downloadIfMissing) return Promise.resolve({result: ReadFileResult.NotFound});
      this.#downloadedRemoteFiles.add(mediaUri);
    }
    const blob = new Blob([svg], {type: 'image/svg+xml'});
    return Promise.resolve({
      result: ReadFileResult.Success,
      fileName: 'demo-picture.svg',
      stream: {
        stream: () => Promise.resolve(blob.stream()),
        arrayBuffer: () => blob.arrayBuffer(),
      },
    });
  }

  async saveFile(streamReference: Blob | ArrayBuffer | Uint8Array, metadata: ILcmFileMetadata): Promise<IUploadFileResponse> {
    const blob = streamReference instanceof Blob
      ? streamReference
      : new Blob([streamReference as BlobPart], {type: metadata.mimeType});
    // The demo stands in for the server, so it enforces the same 10 MB limit the real
    // backend does — exercising the client's TooBig handling without a backend.
    if (blob.size > DEMO_FILE_SIZE_LIMIT) {
      return {result: UploadFileResult.TooBig};
    }
    // Same filename and content as an earlier upload: report AlreadyExists and hand back the
    // existing mediaUri (as the real backend does) so the caller can point a new Picture at it.
    const existing = this.#uploadedFilenames.get(metadata.filename);
    const existingBlob = existing ? this.#uploadedFiles.get(existing) : undefined;
    if (existing && existingBlob && await blobsEqual(existingBlob, blob)) {
      return {result: UploadFileResult.AlreadyExists, mediaUri: existing};
    }
    const mediaUri = `demo-upload/${randomId()}`;
    this.#uploadedFiles.set(mediaUri, blob);
    this.#uploadedFilenames.set(metadata.filename, mediaUri);
    return {result: UploadFileResult.SavedLocally, mediaUri};
  }
}

async function blobsEqual(a: Blob, b: Blob): Promise<boolean> {
  if (a.size !== b.size) return false;
  const bytesA = new Uint8Array(await a.arrayBuffer());
  const bytesB = new Uint8Array(await b.arrayBuffer());
  return bytesA.every((byte, i) => byte === bytesB[i]);
}
