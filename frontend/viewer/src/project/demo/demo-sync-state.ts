import type {ILexboxServer} from '$lib/dotnet-types';
import type {ISyncServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/ISyncServiceJsInvokable';
import {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';

/** What a test wants a demo project with a server to report */
export interface DemoSyncState {
  /** Left out: no sync has a result yet */
  status?: SyncStatus;
  unsent: number;
  /** Left out: the server never answers */
  toReceive?: number;
  /** The dictionary was started here and is on no server */
  hasNoServer?: boolean;
}

/** Reads `state` at each call, so a test can change it without an event */
export function demoSyncService(state: DemoSyncState, server: ILexboxServer): ISyncServiceJsInvokable {
  const implemented: Partial<ISyncServiceJsInvokable> = {
    countUnsentChanges: () => Promise.resolve(state.unsent),
    countPendingCrdtCommits: () => state.toReceive === undefined ? new Promise(() => {}) : Promise.resolve({local: state.unsent, remote: state.toReceive}),
    executeSync: () => Promise.resolve({isSynced: state.status === SyncStatus.Success, missingFromLocal: [], missingFromRemote: []}),
    getLatestSyncedCommitDate: () => Promise.resolve(new Date().toISOString()),
    getCurrentServer: () => Promise.resolve(server),
  };
  return new Proxy(implemented, {
    get: (target, prop: keyof ISyncServiceJsInvokable): unknown =>
      target[prop] ?? (() => Promise.reject(new Error(`${prop} is not available in the demo`))),
  }) as ISyncServiceJsInvokable;
}
