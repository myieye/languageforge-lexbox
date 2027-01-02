import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import {idleWifiSync} from './test/idle-wifi-sync';
import {flushSync, mount, unmount} from 'svelte';
import type {ISyncServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/ISyncServiceJsInvokable';
import {DotnetService, LoginResult, SyncJobStatusEnum} from '$lib/dotnet-types';
import type {IProjectSyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/IProjectSyncStatus';
import type {IProjectData} from '$lib/dotnet-types/generated-types/LcmCrdt/IProjectData';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import type {ISyncJobResult} from '$lib/dotnet-types/generated-types/LexCore/Sync/ISyncJobResult';
import {ProjectSyncStatusEnum} from '$lib/dotnet-types/generated-types/LexCore/Sync/ProjectSyncStatusEnum';
import type {IPendingCommits} from '$lib/dotnet-types/generated-types/FwLiteShared/Sync/IPendingCommits';
import {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
import {FwEventType} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/FwEventType';
import type {IProjectEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IProjectEvent';
import type {ISyncEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/ISyncEvent';
import type {IJoinSessionView} from '$lib/dotnet-types/generated-types/FwLiteShared/LocalSync/Hosting/IJoinSessionView';
import {FullDevice} from '$lib/dotnet-types/generated-types/FwLiteShared/LocalSync/Hosting/FullDevice';
import {JoinSessionState} from '$lib/dotnet-types/generated-types/FwLiteShared/LocalSync/Hosting/JoinSessionState';
import {FolderSyncStatus} from '$lib/dotnet-types/generated-types/FwLiteShared/LocalSync/FolderSyncStatus';

vi.stubGlobal('matchMedia', (query: string) => ({
  matches: false, media: query, onchange: null,
  addEventListener: () => {}, removeEventListener: () => {}, addListener: () => {}, removeListener: () => {}, dispatchEvent: () => false,
}));
vi.stubGlobal('ResizeObserver', class { observe() {} unobserve() {} disconnect() {} });
Element.prototype.animate = () => ({cancel() {}, finish() {}, onfinish: null}) as unknown as Animation;

function fakeSyncService() {
  return {
    // The FieldWorks Classic status is a slow Lexbox request: here it never answers
    getSyncStatus: vi.fn((): Promise<IProjectSyncStatus> => new Promise(() => {})),
    triggerFwHeadlessSync: vi.fn((): Promise<ISyncJobResult> => Promise.resolve({status: SyncJobStatusEnum.Success})),
    countPendingCrdtCommits: vi.fn((): Promise<IPendingCommits> => Promise.resolve({local: 3, remote: 4})),
    countUnsentChanges: vi.fn(() => Promise.resolve<number | undefined>(3)),
    getLatestSyncedCommitDate: vi.fn(() => Promise.resolve(undefined)),
    executeSync: vi.fn(() => Promise.resolve({isSynced: true, missingFromLocal: [], missingFromRemote: []})),
    getCurrentServer: vi.fn(() => Promise.resolve({id: 'test-server', displayName: 'Lexbox', authority: 'https://test-server.com'})),
    syncWithFolder: vi.fn(() => Promise.resolve({status: FolderSyncStatus.Synced, mediaSent: 0, mediaReceived: 0, mediaFailed: 0})),
    getRememberedSyncFolder: vi.fn(() => Promise.resolve<string | undefined>(undefined)),
    ...idleWifiSync,
  } satisfies ISyncServiceJsInvokable;
}

describe('SyncDialog', () => {
  let app: ReturnType<typeof mount> | undefined;
  beforeEach(async () => {
    window.history.replaceState({}, '', '/');
    (await import('$lib/services/service-provider')).setupServiceProvider();
    (await import('$lib/services/browser-app-services')).setupBrowserAppServices();
  });
  afterEach(async () => {
    if (app) await unmount(app);
    app = undefined;
    // An open method goes back in the history on unmount; a slow one would land in the next test
    await (await import('$lib/utils/history')).queueHistoryChange(() => {}, 'after each test');
    // bits-ui restores the body style 24ms after the dialog unmounts; let it run before jsdom is torn down
    await new Promise(resolve => setTimeout(resolve, 50));
    document.body.innerHTML = '';
    // a folder sync test's platform features would otherwise add the folder method to later tests
    window.lexbox?.ServiceProvider?.removeService(DotnetService.PlatformFeaturesService);
    window.lexbox?.ServiceProvider?.removeService(DotnetService.AuthService);
    (await import('$lib/services/platform-features-service')).refreshPlatformFeatures();
    (await import('$lib/feature-flags/feature-flags.svelte')).featureFlags.channel = '';
  });

  async function openDialog(
    syncService: ISyncServiceJsInvokable,
    fieldWorksSync = true,
    {syncStatus, projectData, inParatext = false}: {syncStatus?: SyncStatus, projectData?: IProjectData, inParatext?: boolean} = {},
  ) {
    const supportedFeatures = vi.fn(() => Promise.resolve({sync: true, write: true, fieldWorksSync}));
    // Imported after the stubs above: the dialog reads matchMedia when its module loads
    const syncDialogHost = (await import('./test/SyncDialogHost.svelte')).default;
    const target = document.createElement('div');
    document.body.appendChild(target);
    app = mount(syncDialogHost, {target, props: {syncService, supportedFeatures, syncStatus, projectData, inParatext}});
    flushSync();
    (app as {open: () => void}).open();
    flushSync();
    return supportedFeatures;
  }

  function getButton(name: RegExp): HTMLButtonElement {
    const button = [...document.querySelectorAll('button')].find(b => name.test(b.textContent ?? ''));
    if (!button) throw new Error(`No button matching ${name}: ${document.body.textContent}`);
    return button;
  }

  it('FW Lite sync finishes without waiting on the FieldWorks Classic status', async () => {
    const syncService = fakeSyncService();
    await openDialog(syncService);
    await chooseMethod('Other FieldWorks Lite users');
    await vi.waitFor(() => expect(document.body.textContent).toContain('Pending'));

    const button = getButton(/Sync now/);
    button.click();
    flushSync();
    // Both labels stay in the button so it keeps its size; only the current one is visible
    expect(visibleLabel(button)).toBe('Syncing...');

    await vi.waitFor(() => expect(visibleLabel(button)).toBe('Sync now'));
    expect(syncService.executeSync).toHaveBeenCalledOnce();
    // Only loaded once FieldWorks Classic is chosen
    expect(syncService.getSyncStatus).not.toHaveBeenCalled();
    expect([...document.querySelectorAll('button')].some(b => b.textContent?.includes('Sync your changes'))).toBe(false);
  }, 60_000); // first import transforms the dialog's dependencies

  type SyncMethod = 'Other FieldWorks Lite users' | 'FieldWorks Classic (in Lexbox)' | 'USB drive / folder' | 'Nearby devices';

  function methodButtons(): string[] {
    return [...document.querySelectorAll('button')].map(b => b.textContent?.trim() ?? '').filter(text => /^(Other FieldWorks Lite users|FieldWorks Classic|USB drive)/.test(text));
  }

  // The methods show once the project's features have loaded
  async function chooseMethod(name: SyncMethod) {
    const button = await vi.waitFor(() => {
      const button = [...document.querySelectorAll('button')].find(b => b.textContent?.trim().startsWith(name));
      expect(button).toBeTruthy();
      return button!;
    });
    button.click();
    flushSync();
    expect(document.querySelector('h3')?.textContent).toBe(name);
  }

  function back() {
    document.querySelector<HTMLButtonElement>('button[title="Back"]')!.click();
    flushSync();
  }

  async function systemBack() {
    history.back();
    await new Promise(resolve => window.addEventListener('popstate', resolve, {once: true}));
    await new Promise(resolve => setTimeout(resolve));
    flushSync();
  }

  function dialogOpen() {
    return new URL(location.href).searchParams.get('syncDialogOpen') === 'true';
  }

  it('goes back to the method list on system back, then closes', async () => {
    await openDialog(fakeSyncService());
    await vi.waitFor(() => expect(dialogOpen()).toBe(true));
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await new Promise(resolve => setTimeout(resolve, 50));

    await systemBack();
    expect(dialogOpen()).toBe(true);
    await vi.waitFor(() => expect(methodButtons()).toHaveLength(2));

    await systemBack();
    await vi.waitFor(() => expect(dialogOpen()).toBe(false));
  }, 60_000);

  it('leaves no history entry behind after the back arrow', async () => {
    await openDialog(fakeSyncService());
    await vi.waitFor(() => expect(dialogOpen()).toBe(true));
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await new Promise(resolve => setTimeout(resolve, 50));
    back();
    await vi.waitFor(() => expect(methodButtons()).toHaveLength(2));
    await new Promise(resolve => setTimeout(resolve, 50));

    // the next system back closes the dialog instead of reopening the method
    await systemBack();
    await vi.waitFor(() => expect(dialogOpen()).toBe(false));
  }, 60_000);

  it('closing from a method view leaves no history entries behind', async () => {
    await openDialog(fakeSyncService());
    await vi.waitFor(() => expect(dialogOpen()).toBe(true));
    const startLength = history.length;
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(history.length).toBe(startLength + 1));

    document.querySelector<HTMLButtonElement>('[data-dialog-close]')!.click();
    await vi.waitFor(() => expect(dialogOpen()).toBe(false));
    await new Promise(resolve => setTimeout(resolve, 100));
    // back on the entry from before the dialog opened
    expect(history.state).toEqual({});
  }, 60_000);

  it('focuses the back button on opening a method, and that method on going back', async () => {
    await openDialog(fakeSyncService());
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    expect(document.activeElement?.getAttribute('title')).toBe('Back');
    back();
    await vi.waitFor(() => expect(document.activeElement?.textContent?.trim()).toMatch(/^FieldWorks Classic/));
  }, 60_000);

  function visibleLabel(button: HTMLButtonElement) {
    return [...button.querySelectorAll('.grid > span')].find(s => !s.classList.contains('invisible'))?.textContent;
  }

  it('loads the FieldWorks Classic status only once that method is chosen', async () => {
    const syncService = fakeSyncService();
    await openDialog(syncService);
    await vi.waitFor(() => expect(methodButtons()).toHaveLength(2));
    expect(syncService.getSyncStatus).not.toHaveBeenCalled();
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(syncService.getSyncStatus).toHaveBeenCalledOnce());
  }, 60_000);

  it('shows a failed FieldWorks Classic status inline', async () => {
    const syncService = fakeSyncService();
    syncService.getSyncStatus.mockImplementation(() => Promise.reject(new Error('Lexbox unreachable')));
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(document.body.textContent).toContain(`Couldn't get the FieldWorks Classic status from Lexbox.`));
  }, 60_000);

  it('explains missing access in the FieldWorks Classic view too, without its Sync button', async () => {
    const syncService = fakeSyncService();
    syncService.getSyncStatus.mockImplementation(() => Promise.reject(new Error('Refused')));
    await openDialog(syncService, true, {syncStatus: SyncStatus.NoAccess});
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(document.body.textContent).toContain(`You don't have access to this project`));
    expect(document.body.textContent).not.toContain(`Couldn't get the FieldWorks Classic status`);
    expect([...document.querySelectorAll('button')].filter(b => b.textContent?.trim() === 'Sync')).toHaveLength(0);
  }, 60_000);

  it.each([
    ['says that FieldWorks refused a merge', {crdtChanges: 0, fwdataChanges: 2, refusedMerges: 1}, /applied to FieldWorks Lite\. 1 merge could not be made in FieldWorks Classic, .*come back/],
    ['says how many merges FieldWorks refused', {crdtChanges: 0, fwdataChanges: 2, refusedMerges: 3}, /applied to FieldWorks Lite\. 3 merges could not/],
    ['only says what changed when FieldWorks refused nothing', {crdtChanges: 0, fwdataChanges: 2, refusedMerges: 0}, /applied to FieldWorks Lite\.$/],
  ])('%s', async (_, syncResult, message) => {
    const notifications = await import('$lib/notifications/notifications');
    const notify = vi.spyOn(notifications.AppNotification, 'promise');
    const syncService = fakeSyncService();
    const result: ISyncJobResult = {status: SyncJobStatusEnum.Success, syncResult};
    syncService.triggerFwHeadlessSync.mockResolvedValue(result);
    syncService.getSyncStatus.mockResolvedValue({status: ProjectSyncStatusEnum.ReadyToSync, pendingCrdtChanges: 1, pendingMercurialChanges: 0});
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    const button = await vi.waitFor(() => {
      const button = getButton(/^\s*Sync\s*$/);
      expect(button.disabled).toBe(false);
      return button;
    });
    button.click();
    await vi.waitFor(() => expect(notify).toHaveBeenCalledOnce());
    const {success} = notify.mock.calls[0][1] as {success: (result: ISyncJobResult) => string};
    notify.mockRestore();
    expect(success(result)).toMatch(message);
  }, 60_000);

  it('says that the number of FieldWorks Classic commits is unknown when Lexbox reports -1', async () => {
    const syncService = fakeSyncService();
    syncService.getSyncStatus.mockImplementation(() => Promise.resolve({
      status: ProjectSyncStatusEnum.ReadyToSync,
      pendingCrdtChanges: 0,
      pendingMercurialChanges: -1,
      lastCrdtCommitDate: '2026-01-01T00:00:00Z',
      lastMercurialCommitDate: '2026-01-01T00:00:00Z',
    }));
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(getButton(/^\s*Sync\s*$/).disabled).toBe(false));

    getButton(/^\s*Unknown/).click();
    await vi.waitFor(() => expect(document.body.textContent).toContain(`Lexbox couldn't count the new FieldWorks Classic commits`));
    expect(document.body.textContent).not.toContain('-1');
  }, 60_000);

  it('keeps the FieldWorks Classic status when going back and forth', async () => {
    const syncService = fakeSyncService();
    syncService.getSyncStatus.mockImplementation(() => Promise.resolve({
      status: ProjectSyncStatusEnum.ReadyToSync,
      pendingCrdtChanges: 0,
      pendingMercurialChanges: 5,
    }));
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(document.body.textContent).toContain('New data'));
    back();
    await chooseMethod('Other FieldWorks Lite users');
    back();
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    expect(document.body.textContent).toContain('New data');
    expect(syncService.getSyncStatus).toHaveBeenCalledOnce();
  }, 60_000);

  it('uploads this device\'s changes before loading the FieldWorks Classic status', async () => {
    const syncService = fakeSyncService();
    let finishUpload!: () => void;
    syncService.executeSync.mockImplementation(() => new Promise(resolve => {
      finishUpload = () => resolve({isSynced: true, missingFromLocal: [], missingFromRemote: []});
    }));
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(syncService.executeSync).toHaveBeenCalledOnce());
    expect(syncService.getSyncStatus).not.toHaveBeenCalled();
    finishUpload();
    await vi.waitFor(() => expect(syncService.getSyncStatus).toHaveBeenCalledOnce());
  }, 60_000);

  it('won\'t sync with FieldWorks Classic when this device\'s unsent changes can\'t be counted', async () => {
    const syncService = fakeSyncService();
    syncService.executeSync.mockImplementation(() => Promise.resolve({isSynced: false, missingFromLocal: [], missingFromRemote: []}));
    syncService.countUnsentChanges.mockImplementation(() => Promise.resolve(undefined));
    syncService.getSyncStatus.mockImplementation(() => Promise.resolve({
      status: ProjectSyncStatusEnum.ReadyToSync,
      pendingCrdtChanges: 0,
      pendingMercurialChanges: 0,
    }));
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(document.body.textContent).toContain(`haven't been sent to Lexbox`));
    const syncButton = getButton(/^\s*Sync\s*$/);
    await vi.waitFor(() => expect(syncButton.disabled).toBe(false));
    const notifications = await import('$lib/notifications/notifications');
    const display = vi.spyOn(notifications.AppNotification, 'display');
    syncButton.click();
    await vi.waitFor(() => expect(display).toHaveBeenCalledWith(expect.stringContaining(`haven't been sent to Lexbox`), {type: 'warning'}));
    expect(syncService.triggerFwHeadlessSync).not.toHaveBeenCalled();
    display.mockRestore();
  }, 60_000);

  it('says that changes aren\'t uploaded when Lexbox refuses them', async () => {
    const syncService = fakeSyncService();
    syncService.executeSync.mockImplementation(() => Promise.reject(new Error('refused')));
    const logged = vi.spyOn(console, 'error').mockImplementation(() => {});
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(document.body.textContent).toContain(`haven't been sent to Lexbox`));
    await vi.waitFor(() => expect(syncService.getSyncStatus).toHaveBeenCalled());
    logged.mockRestore();
  }, 60_000);

  it('still syncs with FieldWorks Classic after a failed upload if this device has nothing unsent', async () => {
    const syncService = fakeSyncService();
    syncService.executeSync.mockImplementation(() => Promise.reject(new Error('FieldWorks Lite is likely out of date.')));
    syncService.countUnsentChanges.mockImplementation(() => Promise.resolve(0));
    syncService.getSyncStatus.mockImplementation(() => Promise.resolve({
      status: ProjectSyncStatusEnum.ReadyToSync,
      pendingCrdtChanges: 0,
      pendingMercurialChanges: 1,
    }));
    const notifications = await import('$lib/notifications/notifications');
    const shownError = vi.spyOn(notifications.AppNotification, 'error');
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    const syncButton = getButton(/^\s*Sync\s*$/);
    await vi.waitFor(() => expect(syncButton.disabled).toBe(false));
    expect(shownError).toHaveBeenCalledWith(expect.stringContaining('likely out of date'), expect.anything());
    expect(document.body.textContent).not.toContain(`haven't been sent to Lexbox`);
    syncButton.click();
    await vi.waitFor(() => expect(syncService.triggerFwHeadlessSync).toHaveBeenCalledOnce());
    shownError.mockRestore();
  }, 60_000);

  it('stops warning once a sync in the background has uploaded the changes', async () => {
    const syncService = fakeSyncService();
    syncService.executeSync.mockImplementation(() => Promise.resolve({isSynced: false, missingFromLocal: [], missingFromRemote: []}));
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(document.body.textContent).toContain(`haven't been sent to Lexbox`));

    const syncEvent = {type: FwEventType.Sync, isGlobal: false, status: SyncStatus.Success} satisfies ISyncEvent;
    const projectEvent = {type: FwEventType.ProjectEvent, isGlobal: true, project: {name: 'test-project'} as IProjectEvent['project'], event: syncEvent} satisfies IProjectEvent;
    (await import('$lib/services/event-bus')).useEventBus().notifyEvent(projectEvent);
    await vi.waitFor(() => expect(document.body.textContent).not.toContain(`haven't been sent to Lexbox`));
  }, 60_000);

  it('warns when both the upload and counting unsent changes fail', async () => {
    const syncService = fakeSyncService();
    syncService.executeSync.mockImplementation(() => Promise.reject(new Error('refused')));
    syncService.countUnsentChanges.mockImplementation(() => Promise.reject(new Error('failed')));
    const logged = vi.spyOn(console, 'error').mockImplementation(() => {});
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(document.body.textContent).toContain(`haven't been sent to Lexbox`));
    logged.mockRestore();
  }, 60_000);

  it('reuses the upload from opening the FieldWorks Classic view when syncing', async () => {
    const syncService = fakeSyncService();
    syncService.getSyncStatus.mockImplementation(() => Promise.resolve({
      status: ProjectSyncStatusEnum.ReadyToSync,
      pendingCrdtChanges: 0,
      pendingMercurialChanges: 1, // or the dialog would close itself later, during another test
    }));
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    const syncButton = getButton(/^\s*Sync\s*$/);
    await vi.waitFor(() => expect(syncButton.disabled).toBe(false));
    syncButton.click();
    await vi.waitFor(() => expect(syncService.triggerFwHeadlessSync).toHaveBeenCalledOnce());
    expect(syncService.executeSync).toHaveBeenCalledOnce();
  }, 60_000);

  it('won\'t sync with FieldWorks Classic while this device\'s changes aren\'t on Lexbox', async () => {
    const syncService = fakeSyncService();
    syncService.executeSync.mockImplementation(() => Promise.resolve({isSynced: false, missingFromLocal: [], missingFromRemote: []}));
    syncService.countUnsentChanges.mockImplementation(() => Promise.resolve(2));
    syncService.getSyncStatus.mockImplementation(() => Promise.resolve({
      status: ProjectSyncStatusEnum.ReadyToSync,
      pendingCrdtChanges: 0,
      pendingMercurialChanges: 0,
    }));
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(document.body.textContent).toContain(`Changes on this device haven't been sent to Lexbox yet`));
    const syncButton = getButton(/^\s*Sync\s*$/);
    await vi.waitFor(() => expect(syncButton.disabled).toBe(false));
    const notifications = await import('$lib/notifications/notifications');
    const display = vi.spyOn(notifications.AppNotification, 'display');
    syncButton.click();
    await vi.waitFor(() => expect(display).toHaveBeenCalledWith(expect.stringContaining(`haven't been sent to Lexbox`), {type: 'warning'}));
    expect(syncService.executeSync).toHaveBeenCalledTimes(2);
    expect(syncService.triggerFwHeadlessSync).not.toHaveBeenCalled();
    display.mockRestore();
  }, 60_000);

  // Folder sync is a beta feature, and asks for a name before the first sync in a project without a Lexbox user
  async function enableFolderSync(authorName = 'Test User') {
    (await import('$lib/feature-flags/feature-flags.svelte')).featureFlags.channel = 'beta';
    await (await import('$lib/author/local-author-name.svelte')).useLocalAuthorName().set(authorName);
  }

  async function setFolderSyncSupport(pickFolder: () => Promise<string | undefined>) {
    await enableFolderSync();
    const {fallbackPlatformFeaturesService, refreshPlatformFeatures} = await import('$lib/services/platform-features-service');
    window.lexbox.ServiceProvider.setService(DotnetService.PlatformFeaturesService, {
      ...fallbackPlatformFeaturesService,
      supportsFolderSync: () => Promise.resolve(true),
      hasFolderPicker: () => Promise.resolve(true),
      pickFolder,
    });
    refreshPlatformFeatures();
  }

  it('asks for a typed path where the host has no folder picker', async () => {
    await enableFolderSync();
    const {fallbackPlatformFeaturesService, refreshPlatformFeatures} = await import('$lib/services/platform-features-service');
    const folderExists = vi.fn((path: string) => Promise.resolve(path === '/media/usb'));
    window.lexbox.ServiceProvider.setService(DotnetService.PlatformFeaturesService, {
      ...fallbackPlatformFeaturesService,
      supportsFolderSync: () => Promise.resolve(true),
      folderExists,
    });
    refreshPlatformFeatures();
    const syncService = fakeSyncService();
    await openDialog(syncService);
    await chooseMethod('USB drive / folder');

    await vi.waitFor(() => getButton(/Sync with a folder/).click());
    const input = await vi.waitFor(() => {
      const input = document.querySelector<HTMLInputElement>('#folder-picker-path');
      expect(input).toBeTruthy();
      return input!;
    });
    function typePath(path: string) {
      input.value = path;
      input.dispatchEvent(new Event('input', {bubbles: true}));
      flushSync();
      getButton(/Use this folder/).click();
    }

    typePath('/media/typo');
    await vi.waitFor(() => expect(document.body.textContent).toContain(`This folder doesn't exist.`));
    expect(syncService.syncWithFolder).not.toHaveBeenCalled();

    typePath('/media/usb');
    await vi.waitFor(() => expect(syncService.syncWithFolder).toHaveBeenCalledWith('/media/usb'));
  }, 60_000);

  it('offers folder sync only where the host supports it', async () => {
    const {refreshPlatformFeatures} = await import('$lib/services/platform-features-service');
    window.lexbox.ServiceProvider.removeService(DotnetService.PlatformFeaturesService);
    refreshPlatformFeatures();
    await openDialog(fakeSyncService());
    await vi.waitFor(() => expect(methodButtons()).toHaveLength(2));
    expect(methodButtons()).not.toContainEqual(expect.stringContaining('USB drive'));
  }, 60_000);

  it('syncs with the picked folder, then offers to sync with it again', async () => {
    await setFolderSyncSupport(() => Promise.resolve(String.raw`E:\test-project`));
    const syncService = fakeSyncService();
    syncService.getRememberedSyncFolder
      .mockResolvedValueOnce(undefined)
      .mockResolvedValue(String.raw`E:\test-project`);
    await openDialog(syncService);
    await chooseMethod('USB drive / folder');

    await vi.waitFor(() => getButton(/Sync with a folder/).click());
    await vi.waitFor(() => expect(syncService.syncWithFolder).toHaveBeenCalledWith(String.raw`E:\test-project`));
    await vi.waitFor(() => expect(getButton(/Sync with E:/).title).toBe(String.raw`E:\test-project`));
    expect(document.body.textContent).toContain('Sync with another folder');
    expect(document.body.textContent).not.toContain('Sync with a folder');

    // The method list shows the new folder too
    back();
    await vi.waitFor(() => expect(methodButtons()).toContainEqual(expect.stringContaining(String.raw`Sync with E:`)));
  }, 60_000);

  it('uploads again after a folder sync, which can bring in commits that aren\'t on Lexbox', async () => {
    await setFolderSyncSupport(() => Promise.resolve(String.raw`E:\test-project`));
    const syncService = fakeSyncService();
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(syncService.executeSync).toHaveBeenCalledOnce());
    back();
    await chooseMethod('USB drive / folder');
    await vi.waitFor(() => getButton(/Sync with a folder/).click());
    await vi.waitFor(() => expect(syncService.syncWithFolder).toHaveBeenCalled());
    await vi.waitFor(() => expect(syncService.executeSync).toHaveBeenCalledTimes(2));
  }, 60_000);

  it('keeps the not-uploaded warning after a folder sync, which doesn\'t reach Lexbox', async () => {
    await setFolderSyncSupport(() => Promise.resolve(String.raw`E:\test-project`));
    const syncService = fakeSyncService();
    syncService.executeSync.mockImplementation(() => Promise.resolve({isSynced: false, missingFromLocal: [], missingFromRemote: []}));
    syncService.countUnsentChanges.mockImplementation(() => Promise.resolve(2));
    await openDialog(syncService);
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(document.body.textContent).toContain(`haven't been sent to Lexbox`));
    back();
    await chooseMethod('USB drive / folder');
    await vi.waitFor(() => getButton(/Sync with a folder/).click());
    // The upload after the folder sync fails too, and counts again
    await vi.waitFor(() => expect(syncService.executeSync).toHaveBeenCalledTimes(2));
    back();
    await chooseMethod('FieldWorks Classic (in Lexbox)');
    await vi.waitFor(() => expect(document.body.textContent).toContain(`haven't been sent to Lexbox`));
  }, 60_000);

  it('shows the pictures and audio on their way from a nearby device, and what failed', async () => {
    const {fallbackPlatformFeaturesService, refreshPlatformFeatures} = await import('$lib/services/platform-features-service');
    window.lexbox.ServiceProvider.setService(DotnetService.PlatformFeaturesService, {
      ...fallbackPlatformFeaturesService,
      supportsWifiSync: () => Promise.resolve(true),
    });
    refreshPlatformFeatures();
    (await import('$lib/feature-flags/feature-flags.svelte')).featureFlags.channel = 'nearby-sync';
    const joined = {state: JoinSessionState.Joined, hostAddress: '192.168.137.1:5139', projectName: 'Demo', lastSync: new Date().toISOString(), mediaFailed: 0};
    let join: IJoinSessionView = {...joined, mediaFailed: 2, media: {sending: false, done: 2, total: 12}};
    await openDialog({...fakeSyncService(), getJoinSession: () => Promise.resolve(join)});
    await chooseMethod('Nearby devices');
    await vi.waitFor(() => expect(document.body.textContent).toContain('Receiving pictures and audio: 3 of 12'));
    expect(document.body.textContent).not.toContain("couldn't be copied");

    join = {...joined, media: {sending: true, done: 0, total: 1}};
    await vi.waitFor(() => expect(document.body.textContent).toContain('Sending pictures and audio: 1 of 1'), 5000);
    join = {...joined, mediaFailed: 2};
    await vi.waitFor(() => expect(document.body.textContent).toContain("2 pictures or audio files couldn't be copied"), 5000);
    join = {...joined, mediaFailed: 2, fullDevice: FullDevice.ThisDevice};
    await vi.waitFor(() => expect(document.body.textContent).toContain("There isn't enough space on this device for 2 more pictures and audio files"), 5000);
    join = {...joined, mediaFailed: 1, fullDevice: FullDevice.OtherDevice};
    await vi.waitFor(() => expect(document.body.textContent).toContain("There isn't enough space on the other device for 1 more picture or audio file"), 5000);
    join = joined;
    await vi.waitFor(() => expect(document.body.textContent).not.toMatch(/pictures|audio/), 5000);
  }, 60_000);

  it('hides folder sync outside the beta channel', async () => {
    await setFolderSyncSupport(() => Promise.resolve(undefined));
    (await import('$lib/feature-flags/feature-flags.svelte')).featureFlags.channel = '';
    await openDialog(fakeSyncService());
    await vi.waitFor(() => expect(methodButtons()).toHaveLength(2));
    expect(methodButtons()).not.toContainEqual(expect.stringContaining('USB drive'));
  }, 60_000);

  it('asks for a name before the first folder sync, then uses it', async () => {
    await setFolderSyncSupport(() => Promise.resolve(String.raw`E:\test-project`));
    const authorName = (await import('$lib/author/local-author-name.svelte')).useLocalAuthorName();
    await authorName.set('');
    const syncService = fakeSyncService();
    await openDialog(syncService);
    await chooseMethod('USB drive / folder');

    await vi.waitFor(() => getButton(/Sync with a folder/).click());
    const input = await vi.waitFor(() => {
      const input = document.querySelector<HTMLInputElement>('#author-name');
      expect(input).toBeTruthy();
      return input!;
    });
    getButton(/Continue/).click();
    await vi.waitFor(() => expect(document.body.textContent).toContain('Enter your name'));

    input.value = 'Ana';
    input.dispatchEvent(new Event('input', {bubbles: true}));
    flushSync();
    getButton(/Continue/).click();
    await vi.waitFor(() => expect(syncService.syncWithFolder).toHaveBeenCalledWith(String.raw`E:\test-project`));
    expect(authorName.current).toBe('Ana');
    await vi.waitFor(() => expect(document.body.textContent).toContain('Your changes will show the name Ana.'));
  }, 60_000);

  it('does nothing when the folder picker is cancelled', async () => {
    await setFolderSyncSupport(() => Promise.resolve(undefined));
    const syncService = fakeSyncService();
    await openDialog(syncService);
    await chooseMethod('USB drive / folder');

    await vi.waitFor(() => getButton(/Sync with a folder/).click());
    await vi.waitFor(() => expect(getButton(/Sync with a folder/).disabled).toBe(false));
    expect(syncService.syncWithFolder).not.toHaveBeenCalled();
  }, 60_000);

  const projectData: IProjectData = {name: 'test-project', code: 'test-project', id: 'test-id', clientId: 'test-client', role: UserProjectRole.Editor};
  const notOnLexbox = `This project isn't on Lexbox`;

  it('says what to do when the project is not on Lexbox, and leads home', async () => {
    window.history.replaceState({}, '', '/project/test-project/browse');
    const syncService = fakeSyncService();
    await openDialog({...syncService, getCurrentServer: () => Promise.resolve(undefined)}, true, {projectData});
    await vi.waitFor(() => expect(document.body.textContent).toContain(notOnLexbox));
    expect(document.body.textContent).not.toMatch(/unknown|\?|Last sync/);
    expect(document.querySelector('a[href*="/project/"]')).toBeNull();

    getButton(/Go to home screen/).click();
    await vi.waitFor(() => expect(location.pathname).toBe('/'));
  }, 60_000);

  it('does not send people to the home screen in Paratext, where the project is chosen in Paratext', async () => {
    const syncService = {...fakeSyncService(), getCurrentServer: () => Promise.resolve(undefined)} as unknown as ISyncServiceJsInvokable;
    await openDialog(syncService, true, {projectData, inParatext: true});
    await vi.waitFor(() => expect(document.body.textContent).toContain(notOnLexbox));
    expect(document.body.textContent).not.toContain('home screen');
  }, 60_000);

  it('still offers the other ways to sync when the project is not on Lexbox', async () => {
    await setFolderSyncSupport(() => Promise.resolve(undefined));
    const syncService = {...fakeSyncService(), getCurrentServer: () => Promise.resolve(undefined)} as unknown as ISyncServiceJsInvokable;
    await openDialog(syncService, true, {projectData});
    await vi.waitFor(() => expect(methodButtons()).toHaveLength(2));
    await chooseMethod('USB drive / folder');
    back();
    await chooseMethod('Other FieldWorks Lite users');
    await vi.waitFor(() => expect(document.body.textContent).toContain(notOnLexbox));
  }, 60_000);

  it('never says so for a project that has a server, even before the server is loaded', async () => {
    const syncService = {...fakeSyncService(), getCurrentServer: () => Promise.resolve(undefined)} as unknown as ISyncServiceJsInvokable;
    await openDialog(syncService, false, {projectData: {...projectData, serverId: 'unknown-server.com'}});
    await new Promise(resolve => setTimeout(resolve, 50));
    flushSync();
    expect(document.body.textContent).toContain('Last sync');
    expect(document.body.textContent).not.toContain(notOnLexbox);
  }, 60_000);

  it('shows only the FW Lite sync without FieldWorks sync', async () => {
    const syncService = fakeSyncService();
    const supportedFeatures = await openDialog(syncService, false);
    await vi.waitFor(() => expect(supportedFeatures).toHaveBeenCalled());
    await supportedFeatures.mock.results[0].value;
    await new Promise(resolve => setTimeout(resolve));
    flushSync();
    expect(document.body.textContent).toContain('Pending');
    expect(methodButtons()).toHaveLength(0);
    expect(syncService.getSyncStatus).not.toHaveBeenCalled();

    getButton(/Sync your changes with other FieldWorks Lite users/).click();
    await vi.waitFor(() => expect(document.body.textContent).toContain('when someone with permission syncs them'));
  }, 60_000);

  describe('says what has been sent', () => {
    const allSent = 'All changes on this device have been sent.';
    const threeUnsent = `3 changes on this device haven't been sent yet.`;
    function text() {
      return document.body.textContent ?? '';
    }

    it.each([SyncStatus.Success, SyncStatus.Offline, SyncStatus.NotLoggedIn, SyncStatus.UnknownError, undefined])(
      'in the list and the details when the sync status is %s', async (syncStatus) => {
        // The login button needs it
        window.lexbox.ServiceProvider.setService(DotnetService.AuthService, {
          useSystemWebView: () => Promise.resolve(true),
          logout: () => Promise.resolve(),
          signInWebView: () => Promise.resolve(LoginResult.Success),
          signInWithAnotherAccount: () => Promise.resolve(LoginResult.Success),
          servers: () => Promise.resolve([]),
        });
        const syncService = fakeSyncService();
        // The server never answers, so nothing here may wait for it
        syncService.countPendingCrdtCommits.mockImplementation(() => new Promise(() => {}));
        await openDialog(syncService, true, {syncStatus});
        await vi.waitFor(() => expect(methodButtons()).toHaveLength(2));
        await vi.waitFor(() => expect(methodButtons()[0]).toContain(threeUnsent));
        await chooseMethod('Other FieldWorks Lite users');
        await vi.waitFor(() => expect(text()).toContain(threeUnsent));
        expect(text()).not.toContain('Up to date');
        expect(text()).not.toContain(allSent);
      }, 60_000);

    it('says all is sent without claiming to be up to date when the server cannot be asked', async () => {
      const syncService = fakeSyncService();
      syncService.countUnsentChanges.mockResolvedValue(0);
      syncService.countPendingCrdtCommits.mockResolvedValue({local: 0});
      await openDialog(syncService, false, {syncStatus: SyncStatus.Success});
      await vi.waitFor(() => expect(text()).toContain(allSent));
      expect(text()).not.toContain('Up to date');
      expect(text()).not.toContain('Pending');
    }, 60_000);

    it('has no green dot after a sync that left something unsent', async () => {
      await openDialog(fakeSyncService(), true, {syncStatus: SyncStatus.Success});
      await vi.waitFor(() => expect(text()).toContain(threeUnsent));
      expect(document.querySelector('.bg-green-500')).toBeNull();
      expect(document.querySelector('.bg-amber-500')).not.toBeNull();
    }, 60_000);

    it.each([
      [SyncStatus.Success, 0, 'bg-green-500'],
      [SyncStatus.Success, 3, 'bg-amber-500'],
      [SyncStatus.Success, undefined, 'bg-muted-foreground'],
      [SyncStatus.NoServer, undefined, 'bg-muted-foreground'],
      [undefined, 0, 'bg-muted-foreground'],
      [SyncStatus.Offline, 0, 'bg-red-500'],
      [SyncStatus.UnknownError, 3, 'bg-red-500'],
    ])('with status %s and %s unsent changes, the dot in the list is %s', async (syncStatus, unsent, color) => {
      const syncService = fakeSyncService();
      syncService.countUnsentChanges.mockResolvedValue(unsent);
      await openDialog(syncService, true, {syncStatus});
      await vi.waitFor(() => expect(syncService.countUnsentChanges).toHaveBeenCalled());
      await vi.waitFor(() => expect([...document.querySelectorAll('.size-2.rounded-full')].map(dot => dot.classList.contains(color))).toEqual([true]));
    }, 60_000);

    it('says nothing when the count is unknown', async () => {
      const syncService = fakeSyncService();
      syncService.countUnsentChanges.mockResolvedValue(undefined);
      await openDialog(syncService, false, {syncStatus: SyncStatus.Success});
      await vi.waitFor(() => expect(text()).toContain('Pending'));
      expect(text()).not.toContain(allSent);
      expect(text()).not.toContain('sent yet');
    }, 60_000);

    it('keeps showing unsent changes after a sync that could not send them, and offers another try', async () => {
      const syncService = fakeSyncService();
      syncService.executeSync.mockResolvedValue({isSynced: false, missingFromLocal: [], missingFromRemote: []});
      await openDialog(syncService, false, {syncStatus: SyncStatus.UnknownError});
      await vi.waitFor(() => expect(text()).toContain('Sync failed'));

      getButton(/Try again/).click();
      await vi.waitFor(() => expect(syncService.executeSync).toHaveBeenCalledOnce());
      await vi.waitFor(() => expect(visibleLabel(getButton(/Try again/))).toBe('Try again'));
      expect(text()).toContain(threeUnsent);
      expect(text()).toMatch(/Tried at \d+:\d\d.*\. It did not work\./);
    }, 60_000);

    it("doesn't say that a sync finished when it threw", async () => {
      const syncService = fakeSyncService();
      const rejected = vi.fn((reason: unknown) => String(reason));
      process.once('unhandledRejection', rejected);
      syncService.executeSync.mockRejectedValue(new Error('refused'));
      await openDialog(syncService, false, {syncStatus: SyncStatus.UnknownError});
      await vi.waitFor(() => expect(text()).toContain('Sync failed'));

      getButton(/Try again/).click();
      await vi.waitFor(() => expect(rejected).toHaveBeenCalled());
      await vi.waitFor(() => expect(text()).toMatch(/Tried at \d+:\d\d.*\. It did not work\./));
      expect(text()).not.toContain('Finished at');
    }, 60_000);

    it('keeps saying when a sync that was started here finished', async () => {
      const syncService = fakeSyncService();
      let finish = () => {};
      syncService.executeSync.mockImplementation(() => new Promise(resolve => finish = () => resolve({isSynced: true, missingFromLocal: [], missingFromRemote: []})));
      await openDialog(syncService, false, {syncStatus: SyncStatus.Success});
      await vi.waitFor(() => expect(text()).toContain('Pending'));
      expect(text()).not.toContain('Finished at');

      getButton(/Sync now/).click();
      await vi.waitFor(() => expect(syncService.executeSync).toHaveBeenCalledOnce());
      expect(text()).not.toContain('Finished at');
      finish();
      await vi.waitFor(() => expect(document.querySelector('[role="status"]')?.textContent).toMatch(/Finished at \d+:\d\d.*\./));
      (app as {notifySync: (status: SyncStatus) => void}).notifySync(SyncStatus.Success);
      await new Promise(resolve => setTimeout(resolve, 20));
      expect(text()).toContain('Finished at');
    }, 60_000);

    it.each(['list', 'details'])('counts again in the %s when an edit from another window could not be sent', async (view) => {
      const syncService = fakeSyncService();
      syncService.countUnsentChanges.mockResolvedValue(0);
      await openDialog(syncService, view === 'list', {syncStatus: SyncStatus.Success});
      await vi.waitFor(() => expect(text()).toContain(allSent));

      syncService.countUnsentChanges.mockResolvedValue(3);
      (app as {notifySync: (status: SyncStatus) => void}).notifySync(SyncStatus.Offline);
      await vi.waitFor(() => expect(text()).toContain(threeUnsent));
      expect(text()).not.toContain(allSent);
    }, 60_000);

    it.each(['list', 'details'])('ignores an outdated count that arrives late in the %s', async (view) => {
      const syncService = fakeSyncService();
      const answers: ((count: number) => void)[] = [];
      syncService.countUnsentChanges.mockImplementation(() => new Promise(resolve => answers.push(resolve)));
      await openDialog(syncService, view === 'list', {syncStatus: SyncStatus.Success});
      if (view === 'list') await vi.waitFor(() => expect(methodButtons()).toHaveLength(2));
      await vi.waitFor(() => expect(answers).not.toHaveLength(0));

      syncService.countUnsentChanges.mockResolvedValue(3);
      (app as {notifySync: (status: SyncStatus) => void}).notifySync(SyncStatus.Success);
      await vi.waitFor(() => expect(text()).toContain(threeUnsent));
      answers.forEach(answer => answer(0));
      await new Promise(resolve => setTimeout(resolve, 20));
      expect(text()).toContain(threeUnsent);
      expect(text()).not.toContain(allSent);
    }, 60_000);

    it('counts again after a sync instead of assuming everything was sent', async () => {
      const syncService = fakeSyncService();
      await openDialog(syncService, false, {syncStatus: SyncStatus.Success});
      await vi.waitFor(() => expect(text()).toContain(threeUnsent));

      // an edit made while the sync ran
      syncService.countUnsentChanges.mockResolvedValue(1);
      getButton(/Sync now/).click();
      await vi.waitFor(() => expect(text()).toContain(`1 change on this device hasn't been sent yet.`));
      expect(text()).not.toContain('Up to date');
    }, 60_000);
  });
});
