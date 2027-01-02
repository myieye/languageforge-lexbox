import type {ILateEdits} from '$lib/dotnet-types/generated-types/LcmCrdt/Merging/ILateEdits';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import type {InMemoryDemoApi} from '$project/demo/in-memory-demo-api';
import type {IMiniLcmJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IMiniLcmJsInvokable';
import type {DemoReversalEntry} from '$project/demo/in-memory-demo-api';
import type {IProjectData} from '$lib/dotnet-types/generated-types/LcmCrdt/IProjectData';
import type {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import type {DemoSyncState} from '$project/demo/demo-sync-state';
import type {IAllomorph} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IAllomorph';
import type {INewAllomorphType} from '$lib/dotnet-types/generated-types/MiniLcm/Models/INewAllomorphType';
import type {ICustomView} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ICustomView';
import type {ICustomFieldDefinition} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ICustomFieldDefinition';

export { }; // for some reason this is required in order to make global changes

declare global {
  interface Window {
    // eslint-disable-next-line @typescript-eslint/naming-convention
    __PLAYWRIGHT_UTILS__: {
      demoApi: IMiniLcmJsInvokable & Pick<InMemoryDemoApi, 'reviews' | 'receiveChange' | 'receiveMarks' | 'updateEntry'> & {
        /** Gives the demo project reversal entries, by the index's writing system, and announces them like a sync does. */
        setReversalIndexes: (indexes: Record<string, DemoReversalEntry[]>, from?: 'lexbox' | 'another device') => void;
      };
      /** Toggle demo write feature and refetch project features. */
      setWrite: (write: boolean) => Promise<void>;
      /** Turns comments on (they are off by default) and signs a user in to write them. */
      enableComments: (userId?: string) => Promise<void>;
      /** Toggle the demo's "Open in FieldWorks" feature (off by default) and refetch project features. */
      setOpenWithFlex: (openWithFlex: boolean) => Promise<void>;
      /** Gives the demo the allomorphs of a FieldWorks project (not supported by default) and refetches project features. */
      setAllomorphs: (allomorphs: IAllomorph[], newType?: INewAllomorphType) => Promise<void>;
      setHasHardwareKeyboard: (value: boolean) => void;
      setMerging: (offer: boolean, undo?: boolean) => Promise<void>;
      /** Create a custom view and refresh the app's list of views. */
      addCustomView: (customView: ICustomView) => Promise<ICustomView>;
      /** Change a custom view, as another device syncing an edit of it would. */
      updateCustomView: (customView: ICustomView) => Promise<ICustomView>;
      /** Replace the project's custom fields, as a sync would after a change in FieldWorks. */
      setCustomFields: (definitions: ICustomFieldDefinition[]) => void;
      /** Gives the demo project data with this role (by default it has none, which counts as a manager). */
      setProjectRole: (role: UserProjectRole, lastUserId?: string) => void;
      /** The demo has no history until a test sets one. */
      setHistoryService: (historyService: IHistoryServiceJsInvokable, projectData?: IProjectData) => void;
      /** Connects the demo project to a server and reports this sync state. */
      setSyncState: (state: DemoSyncState) => Promise<void>;
      /** Turns the demo into a project that was set up without audio. */
      removeAudio: () => Promise<void>;
      /** Turns on audio as a teammate would, and announces it like a sync does. */
      receiveAudio: (audioWsId: string) => Promise<void>;
      receiveLateEdits: (edits: ILateEdits[]) => void;
    };
  }
}
