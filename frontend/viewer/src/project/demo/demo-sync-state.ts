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
}

export function demoSyncService({status, unsent, toReceive}: DemoSyncState, server: ILexboxServer): ISyncServiceJsInvokable {
  const implemented: Partial<ISyncServiceJsInvokable> = {
    countUnsentChanges: () => Promise.resolve(unsent),
    countPendingCrdtCommits: () => toReceive === undefined ? new Promise(() => {}) : Promise.resolve({local: unsent, remote: toReceive}),
    executeSync: () => Promise.resolve({isSynced: status === SyncStatus.Success, missingFromLocal: [], missingFromRemote: []}),
    getLatestSyncedCommitDate: () => Promise.resolve(new Date().toISOString()),
    getCurrentServer: () => Promise.resolve(server),
  };
  return new Proxy(implemented, {
    get: (target, prop: keyof ISyncServiceJsInvokable): unknown =>
      target[prop] ?? (() => Promise.reject(new Error(`${prop} is not available in the demo`))),
  }) as ISyncServiceJsInvokable;
}
