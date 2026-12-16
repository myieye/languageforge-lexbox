import {createContext, onDestroy} from 'svelte';
import {on} from 'svelte/events';
import {watch} from 'runed';
import type {ISyncHealth} from '$lib/dotnet-types/generated-types/FwLiteShared/Sync/ISyncHealth';
import {LoginState} from '$lib/dotnet-types/generated-types/FwLiteShared/Auth/LoginState';
import {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
import type {ISyncServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/ISyncServiceJsInvokable';
import {useProjectContext} from '$project/project-context.svelte';
import {useProjectEventBus} from '$lib/services/event-bus';

export type SyncBannerKind = 'logged-out' | 'unshared' | 'stale';

const DAY_MS = 24 * 60 * 60 * 1000;
const UNSHARED_AFTER_DAYS = 7;
const STALE_AFTER_DAYS = 30;
const RECHECK_ON_RESUME_AFTER_MS = 60 * 1000;
const SYNCED_NOTICE_MS = 3000;
// Survives the full page load that FW Lite Web's log in redirect causes
const LOGIN_RETURN_KEY = 'fw-lite-login-return';

const [getSyncHealth, setSyncHealth] = createContext<SyncHealthState>();

export function initSyncHealth(): SyncHealthState {
  const projectContext = useProjectContext();
  const state = new SyncHealthState(() => projectContext.syncService, () => projectContext.projectCode);
  useProjectEventBus().onSync(e => state.onSyncEvent(e.status));
  // Also the check on project open
  watch(() => projectContext.syncService, () => void state.refresh());
  onDestroy(state.listen());
  setSyncHealth(state);
  return state;
}

export function useSyncHealth(): SyncHealthState {
  return getSyncHealth();
}

/**
 * Whether this project's changes are reaching the team. Checked on project open, on resume and after each sync;
 * there's no timer.
 */
export class SyncHealthState {
  /** undefined until loaded; null for a project that isn't connected to a server */
  health = $state<ISyncHealth | null>();
  lastStatus = $state<SyncStatus>();
  online = $state(typeof navigator === 'undefined' || navigator.onLine);
  syncing = $state(false);
  justSynced = $state(false);
  /** Until it's done, the health from before the log in would show the wrong banner */
  syncingAfterLogin = $state(false);
  #lastCheck = 0;
  #syncedTimer: ReturnType<typeof setTimeout> | undefined;
  #syncService: () => ISyncServiceJsInvokable | undefined;
  #projectCode: () => string | undefined;

  constructor(syncService: () => ISyncServiceJsInvokable | undefined, projectCode: () => string | undefined) {
    this.#syncService = syncService;
    this.#projectCode = projectCode;
  }

  get connected(): boolean {
    return !!this.health;
  }

  get loggedOut(): boolean {
    return this.health?.login === LoginState.LoggedOut;
  }

  get localChanges(): number {
    return this.health?.localChanges ?? 0;
  }

  /** Includes a server we couldn't reach on the last sync; a retry may still work, so only `!online` blocks one */
  get offline(): boolean {
    return !this.online || this.lastStatus === SyncStatus.Offline;
  }

  get failed(): boolean {
    return this.lastStatus === SyncStatus.UnknownError;
  }

  get daysSinceSync(): number | undefined {
    const date = this.health?.lastSyncDate;
    return date ? Math.floor((Date.now() - Date.parse(date)) / DAY_MS) : undefined;
  }

  get banner(): SyncBannerKind | undefined {
    if (!this.health) return undefined;
    if (this.loggedOut) return 'logged-out';
    const days = this.daysSinceSync;
    // No sync date with changes waiting means they've never been shared
    if (this.localChanges > 0 && (days === undefined || days > UNSHARED_AFTER_DAYS)) return 'unshared';
    if (!this.offline && this.localChanges === 0 && days !== undefined && days > STALE_AFTER_DAYS) return 'stale';
    return undefined;
  }

  async refresh(): Promise<void> {
    const service = this.#syncService();
    if (!service) {
      this.health = null;
      return;
    }
    this.#lastCheck = Date.now();
    this.health = (await service.getSyncHealth()) ?? null;
  }

  async syncNow(): Promise<void> {
    const service = this.#syncService();
    if (!service || this.syncing) return;
    this.syncing = true;
    try {
      const result = await service.executeSync(false);
      // The sync event fires before the sync date is saved, so this is the refresh that sees it
      await this.refresh();
      if (result.isSynced) this.#showSynced();
    } finally {
      this.syncing = false;
    }
  }

  async afterLogin(): Promise<void> {
    this.syncingAfterLogin = true;
    try {
      await this.syncNow();
    } finally {
      this.syncingAfterLogin = false;
    }
  }

  /** Call before a log in that leaves the page, so the reloaded page can say it synced */
  markLoginReturn(): void {
    const code = this.#projectCode();
    if (code) sessionStorage.setItem(LOGIN_RETURN_KEY, code);
  }

  track(banner: SyncBannerKind, action: 'shown' | 'dismissed' | 'log-in-clicked'): void {
    void this.#syncService()?.trackSyncBanner(banner, action, this.daysSinceSync ?? -1, this.localChanges);
  }

  onSyncEvent(status: SyncStatus): void {
    this.lastStatus = status;
    if (status === SyncStatus.Success && this.#consumeLoginReturn()) this.#showSynced();
    void this.refresh();
  }

  listen(): () => void {
    const offVisibility = on(document, 'visibilitychange', () => {
      if (document.visibilityState !== 'visible') return;
      if (Date.now() - this.#lastCheck < RECHECK_ON_RESUME_AFTER_MS) return;
      void this.refresh();
    });
    const offOnline = on(window, 'online', () => {
      this.online = true;
      if (this.lastStatus === SyncStatus.Offline) this.lastStatus = undefined;
      void this.refresh();
    });
    const offOffline = on(window, 'offline', () => this.online = false);
    return () => {
      offVisibility();
      offOnline();
      offOffline();
      clearTimeout(this.#syncedTimer);
    };
  }

  #consumeLoginReturn(): boolean {
    const code = this.#projectCode();
    if (!code || sessionStorage.getItem(LOGIN_RETURN_KEY) !== code) return false;
    sessionStorage.removeItem(LOGIN_RETURN_KEY);
    return true;
  }

  #showSynced(): void {
    this.justSynced = true;
    clearTimeout(this.#syncedTimer);
    this.#syncedTimer = setTimeout(() => this.justSynced = false, SYNCED_NOTICE_MS);
  }
}
