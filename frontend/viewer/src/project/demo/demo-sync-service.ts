import type {ISyncServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/ISyncServiceJsInvokable';
import type {ISyncHealth} from '$lib/dotnet-types/generated-types/FwLiteShared/Sync/ISyncHealth';
import {LoginState} from '$lib/dotnet-types/generated-types/FwLiteShared/Auth/LoginState';
import {type IAuthService, LoginResult} from '$lib/dotnet-types';

export type TrackedSyncBannerEvent = {banner: string, action: string};

/** A server-connected project for tests of the sync banner: health is whatever the test sets, and syncing always works. */
export class DemoSyncService {
  health: ISyncHealth;
  readonly tracked: TrackedSyncBannerEvent[] = [];

  constructor(health: ISyncHealth) {
    this.health = health;
  }

  readonly #implemented: Partial<ISyncServiceJsInvokable> = {
    getSyncHealth: () => Promise.resolve(this.health),
    executeSync: () => {
      if (this.health.login === LoginState.LoggedOut) return Promise.resolve({isSynced: false, missingFromLocal: [], missingFromRemote: []});
      this.health = {...this.health, localChanges: 0, lastSyncDate: new Date().toISOString()};
      return Promise.resolve({isSynced: true, missingFromLocal: [], missingFromRemote: []});
    },
    trackSyncBanner: (banner: string, action: string) => {
      this.tracked.push({banner, action});
      return Promise.resolve();
    },
  };

  readonly syncService = new Proxy(this.#implemented, {
    get: (target, prop: keyof ISyncServiceJsInvokable): unknown =>
      target[prop] ?? (() => Promise.reject(new Error(`${prop} is not available in the demo`))),
  }) as ISyncServiceJsInvokable;

  readonly authService: IAuthService = {
    servers: () => Promise.resolve([]),
    useSystemWebView: () => Promise.resolve(true),
    signInWebView: () => {
      this.health = {...this.health, login: LoginState.LoggedIn};
      return Promise.resolve(LoginResult.Success);
    },
    logout: () => Promise.resolve(),
  };
}
