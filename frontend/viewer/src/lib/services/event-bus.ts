import {DotnetService, type IEntry, ProjectDataFormat} from '$lib/dotnet-types';
import {useService} from '$lib/services/service-provider';
import type {IJsEventListener} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IJsEventListener';
import type {IFwEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IFwEvent';
import {FwEventType} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/FwEventType';
import type {IEntriesChangedEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IEntriesChangedEvent';
import type {ICommentsChangedEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/ICommentsChangedEvent';
import type {IPartsOfSpeechChangedEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IPartsOfSpeechChangedEvent';
import type {IProjectEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IProjectEvent';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';
import {onDestroy} from 'svelte';
import {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
import {delay} from '$lib/utils/time';
import type {ISyncEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/ISyncEvent';
import type {ILateEditsOfMergedEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/ILateEditsOfMergedEvent';
import type {IProjectRoleChangedEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IProjectRoleChangedEvent';

declare global {
  interface Window {
    // eslint-disable-next-line @typescript-eslint/naming-convention -- Blazor's own name
    Blazor?: {defaultReconnectionHandler?: {onConnectionUp(): void}};
  }
}

export enum CloseReason {
  User = 0,
  Locked = 1,
}

interface OnEventOptions {
  includeLast?: boolean;
}

export class EventBus {
  private _onEvent = new Set<(event: IFwEvent) => void>();
  private _onProjectClosed = new Set<(reason: CloseReason) => void>();
  #jsEventListener: IJsEventListener;
  #readNumber = 1;
  #currentLoop = 0;

  private _lastEventCache: Record<string, Partial<Record<FwEventType, IFwEvent>>> = {};
  constructor() {
    this.#jsEventListener = useService(DotnetService.JsEventListener);
    void this.eventLoop(this.#jsEventListener);
    // The read that was waiting may never be answered, so a new loop asks for the same events again.
    onBackendReconnected(() => void this.eventLoop(this.#jsEventListener));
    this.onEvent(event => {
      if (isProjectEvent(event)) {
        this._lastEventCache[event.project.name] ??= {};
        this._lastEventCache[event.project.name][event.event.type] = event.event;
      }
    });
  }

  private async eventLoop(jsEventListener: IJsEventListener) {
    const loop = ++this.#currentLoop;
    let failures = 0;
    while (true) {
      let events: IFwEvent[];
      try {
        events = await jsEventListener.nextEventsAsync(this.#readNumber);
        if (loop !== this.#currentLoop) return;
        this.#readNumber++;
        failures = 0;
      } catch (error) {
        if (loop !== this.#currentLoop) return;
        // Not repeated: if the events can't be sent, they never will be.
        this.#readNumber++;
        // One failed read must not end event delivery for the rest of the session, so keep reading.
        // Only the first failure in a row goes to the global error handler, so a lasting outage is one toast.
        if (failures++ === 0) setTimeout(() => { throw error; });
        await delay(Math.min(1000 * failures, 10_000));
        if (loop !== this.#currentLoop) return;
        continue;
      }
      // An empty batch means the listener was disposed.
      if (!events.length) return;
      events.forEach(event => this.notifyEvent(event));
    }
  }

  public notifyEvent(event: IFwEvent) {
    // Deferred so the read loop isn't blocked. Subscribers are read when the task runs, not now: one that
    // subscribes in between (e.g. onSync, after reading the not-yet-updated cache) must still get this event.
    setTimeout(() => this._onEvent.forEach(callback => {
      try {
        callback(event);
      } catch (error) {
        // Let the other callbacks run; the rethrow still reaches the global error handler.
        setTimeout(() => { throw error; });
      }
    }));
  }

  public onProjectClosed(callback: (reason: CloseReason) => void): () => void {
    this._onProjectClosed.add(callback);
    return () => this._onProjectClosed.delete(callback);
  }

  public notifyProjectClosed(reason: CloseReason) {
    this._onProjectClosed.forEach(callback => callback(reason));
  }

  public onEvent(callback: (event: IFwEvent) => void): () => void {
    this._onEvent.add(callback);
    return () => this._onEvent.delete(callback);
  }

  public onEventType<T>(type: FwEventType, callback: (event: T) => void, options?: OnEventOptions) {
    if (options?.includeLast) {
      this.#jsEventListener.lastEvent(type).then(event => {
        if (!event) return;
        callback(event as T);
      }).catch(e => console.error('Error getting last event', e));
    }
    onDestroy(this.onEvent((event: IFwEvent) => {
      if (event.type === type) {
        callback(event as T);
      }
    }));
  }

  /** Not tied to a component's lifecycle: the caller must call the returned unsubscribe. */
  public onProjectRoleChanged(projectCode: string, callback: (event: IProjectRoleChangedEvent) => void): () => void {
    return this.onEvent(event => {
      if (isProjectEvent(event) && event.project.name === projectCode && isProjectRoleChangedEvent(event.event)) {
        callback(event.event);
      }
    });
  }

  /** Not tied to a component's lifecycle: the caller must call the returned unsubscribe. Only CRDT projects can be deleted. */
  public onProjectDeleted(projectCode: string, callback: () => void): () => void {
    return this.onEvent(event => {
      if (isProjectEvent(event) && event.project.name === projectCode && event.event.type === FwEventType.ProjectDeleted) {
        callback();
      }
    });
  }

  /** Not tied to a component's lifecycle: the caller must call the returned unsubscribe. */
  public onCustomFieldsChanged(projectCode: string, callback: () => void): () => void {
    return this.onEvent(event => {
      if (isProjectEvent(event) && event.project.name === projectCode && event.event.type === FwEventType.CustomFieldsChanged) {
        callback();
      }
    });
  }

  /** Not tied to a component's lifecycle: the caller must call the returned unsubscribe. */
  public onProjectEntriesChanged(projectCode: string, callback: (event: IEntriesChangedEvent) => void): () => void {
    return this.onEvent(event => {
      if (isProjectEvent(event) && event.project.name === projectCode && isEntriesChangedEvent(event.event)) {
        callback(event.event);
      }
    });
  }

  public getLastEvent<T extends IFwEvent>(projectCode: string, eventType: FwEventType): T | undefined {
    return this._lastEventCache[projectCode]?.[eventType] as T;
  }

  public notifyEntryUpdated(entry: IEntry) {
    console.error('notifyEntryUpdated, no longer supported', entry);
  }
}

/** Only the web version has a connection to lose; in the apps the backend is in-process and Blazor has no such handler. */
function onBackendReconnected(callback: () => void): void {
  const handler = window.Blazor?.defaultReconnectionHandler;
  if (!handler) return;
  const onConnectionUp = handler.onConnectionUp.bind(handler);
  handler.onConnectionUp = () => {
    onConnectionUp();
    callback();
  };
}

export class ProjectEventBus {

  constructor(private projectContext: ProjectContext, private eventBus: EventBus) {
  }

  get projectCode() {
    return this.projectContext.projectCode;
  }

  public notifyEntryDeleted(entryId: string) {
    this.notifyProjectEvent({changedEntryIds: [], deletedEntryIds: [entryId], type: FwEventType.EntriesChanged, isGlobal: false} satisfies IEntriesChangedEvent);
  }

  public notifyEntryUpdated(entry: IEntry) {
    this.notifyProjectEvent({changedEntryIds: [entry.id], deletedEntryIds: [], type: FwEventType.EntriesChanged, isGlobal: false} satisfies IEntriesChangedEvent);
  }

  public notifySync(status: SyncStatus) {
    this.notifyProjectEvent({status, type: FwEventType.Sync, isGlobal: false} satisfies ISyncEvent);
  }

  public notifyLateEditsOfMerged(edits: ILateEditsOfMergedEvent['edits']) {
    this.notifyProjectEvent({edits, type: FwEventType.LateEditsOfMerged, isGlobal: false} satisfies ILateEditsOfMergedEvent);
  }

  public notifyCommentsChanged(readStatusOnly = false) {
    this.notifyProjectEvent({readStatusOnly, type: FwEventType.CommentsChanged, isGlobal: false} satisfies ICommentsChangedEvent);
  }

  public notifyWritingSystemsChanged() {
    this.notifyProjectEvent({type: FwEventType.WritingSystemsChanged, isGlobal: false});
  }

  /** For the demo: other devices changed something that belongs to entries, such as the reversal index */
  public notifyEntriesChanged() {
    this.notifyProjectEvent({changedEntryIds: [], deletedEntryIds: [], type: FwEventType.EntriesChanged, isGlobal: false} satisfies IEntriesChangedEvent);
  }

  /** For the demo, which has no server to sync with */
  public notifySynced() {
    this.notifyProjectEvent({status: SyncStatus.Success, type: FwEventType.Sync, isGlobal: false} satisfies ISyncEvent);
  }

  private notifyProjectEvent<T extends IFwEvent>(event: T) {
    this.eventBus.notifyEvent({
      type: FwEventType.ProjectEvent,
      isGlobal: true,
      project: {name: this.projectCode, dataFormat: ProjectDataFormat.Harmony},
      event: event
    } as IProjectEvent);
  }

  public onEntryUpdated(callback: (entryId: string) => void) {
    this.onProjectEvent(event => {
      if (isEntriesChangedEvent(event)) {
        event.changedEntryIds.forEach(callback);
      }
    });
  }

  public onEntryDeleted(callback: (entryId: string) => void) {
    this.onProjectEvent(event => {
      if (isEntriesChangedEvent(event)) {
        event.deletedEntryIds.forEach(callback);
      }
    });
  }

  // Bulk subscription: one callback per sync/edit, for consumers that re-query
  // the whole set rather than react per entry (the list, stats).
  public onEntriesChanged(callback: (event: IEntriesChangedEvent) => void) {
    this.onProjectEvent(event => {
      if (isEntriesChangedEvent(event)) {
        callback(event);
      }
    });
  }

  // One callback per change; consumers re-query.
  public onCommentsChanged(callback: (event: ICommentsChangedEvent) => void) {
    this.onProjectEvent(event => {
      if (isCommentsChangedEvent(event)) {
        callback(event);
      }
    });
  }

  public onPartsOfSpeechChanged(callback: (event: IPartsOfSpeechChangedEvent) => void) {
    this.onProjectEvent(event => {
      if (isPartsOfSpeechChangedEvent(event)) {
        callback(event);
      }
    });
  }

  // One callback per sync that brought any; consumers re-query.
  public onWritingSystemsChanged(callback: () => void) {
    this.onProjectEvent(event => {
      if (event.type === FwEventType.WritingSystemsChanged) callback();
    });
  }

  public onLateEditsOfMerged(callback: (event: ILateEditsOfMergedEvent) => void) {
    this.onProjectEvent(event => {
      if (event.type === FwEventType.LateEditsOfMerged) callback(event as ILateEditsOfMergedEvent);
    });
  }

  public onSync(callback: (event: ISyncEvent) => void) {
    const lastEvent = this.eventBus.getLastEvent<ISyncEvent>(this.projectCode, FwEventType.Sync);
    if (lastEvent) callback(lastEvent);
    this.onProjectEvent(event => {
      if (isSyncEvent(event)) {
        callback(event);
      }
    });
  }

  private onProjectEvent(callback: (event: IFwEvent) => void) {
    const onProjectEventCallback = (event: IFwEvent) => {
      if (isProjectEvent(event) && event.project.name === this.projectCode) {
        callback(event.event);
      }
    }
    onDestroy(this.eventBus.onEvent(onProjectEventCallback));
  }
}

// Kept on window rather than in a module variable: when Vite HMR re-runs this module, a fresh EventBus
// would start a second read loop on the same dotnet listener and the two loops would split the events.
export function useEventBus(): EventBus {
  return window.lexbox.EventBus ??= new EventBus();
}

export function useProjectEventBus() {
  return new ProjectEventBus(useProjectContext(), useEventBus());
}

function isEntriesChangedEvent(event: IFwEvent): event is IEntriesChangedEvent {
  return event.type === FwEventType.EntriesChanged;
}

function isCommentsChangedEvent(event: IFwEvent): event is ICommentsChangedEvent {
  return event.type === FwEventType.CommentsChanged;
}

function isPartsOfSpeechChangedEvent(event: IFwEvent): event is IPartsOfSpeechChangedEvent {
  return event.type === FwEventType.PartsOfSpeechChanged;
}

function isProjectEvent(event: IFwEvent): event is IProjectEvent {
  return event.type === FwEventType.ProjectEvent;
}

function isSyncEvent(event: IFwEvent): event is ISyncEvent {
  return event.type === FwEventType.Sync;
}

function isProjectRoleChangedEvent(event: IFwEvent): event is IProjectRoleChangedEvent {
  return event.type === FwEventType.ProjectRoleChanged;
}
