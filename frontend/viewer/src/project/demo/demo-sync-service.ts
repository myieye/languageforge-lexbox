import type {ISyncServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/ISyncServiceJsInvokable';
import type {ISyncHealth} from '$lib/dotnet-types/generated-types/FwLiteShared/Sync/ISyncHealth';
import {LoginState} from '$lib/dotnet-types/generated-types/FwLiteShared/Auth/LoginState';
import {type IAuthService, LoginResult} from '$lib/dotnet-types';

export type TrackedSyncBannerEvent = {banner: string, action: string};
export type DemoSyncCall = 'signIn' | 'sync';

/** A server-connected project for tests of the sync banner: health is whatever the test sets, and syncing always works. */
export class DemoSyncService {
  health: ISyncHealth;
  readonly tracked: TrackedSyncBannerEvent[] = [];
  readonly #held = new Map<DemoSyncCall, {promise: Promise<void>, release: () => void}>();

  constructor(health: ISyncHealth) {
    this.health = health;
  }

  readonly #implemented: Partial<ISyncServiceJsInvokable> = {
    getSyncHealth: () => Promise.resolve(this.health),
    executeSync: async () => {
      await this.#held.get('sync')?.promise;
      if (this.health.login === LoginState.LoggedOut) return {isSynced: false, missingFromLocal: [], missingFromRemote: []};
      this.health = {...this.health, localChanges: 0, oldestLocalChange: undefined};
      return {isSynced: true, missingFromLocal: [], missingFromRemote: []};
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
    signInWebView: async () => {
      await this.#held.get('signIn')?.promise;
      this.health = {...this.health, login: LoginState.LoggedIn};
      return LoginResult.Success;
    },
    logout: () => Promise.resolve(),
  };

  /** Makes calls of this kind wait until {@link release}, so a test can see their loading state */
  hold(call: DemoSyncCall): void {
    let release!: () => void;
    const promise = new Promise<void>(resolve => release = resolve);
    this.#held.set(call, {promise, release});
  }

  release(call: DemoSyncCall): void {
    this.#held.get(call)?.release();
    this.#held.delete(call);
  }
}
