import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import {flushSync, mount, unmount} from 'svelte';

import type {IHarmonyResource} from '$lib/dotnet-types/generated-types/SIL/Harmony/Resource/IHarmonyResource';
import type {IMediaFilesServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IMediaFilesServiceJsInvokable';
import {AppNotification} from '$lib/notifications/notifications';
import {ConnectionStatus} from '$lib/dotnet-types/generated-types/MiniLcm/Project/ConnectionStatus';

vi.stubGlobal('matchMedia', (query: string) => ({
  matches: false, media: query, onchange: null,
  addEventListener: () => {}, removeEventListener: () => {}, addListener: () => {}, removeListener: () => {}, dispatchEvent: () => false,
}));

const localFile = {id: 'local', local: true, remote: false, localPath: '/media/local.png'} as IHarmonyResource;
const uploadedFile = {id: 'uploaded', local: true, remote: true, localPath: '/media/uploaded.png'} as IHarmonyResource;
const remoteFile = {id: 'remote', local: false, remote: true} as IHarmonyResource;

describe('MediaManagerView', () => {
  let app: ReturnType<typeof mount> | undefined;
  const display = vi.spyOn(AppNotification, 'display').mockImplementation(() => {});

  beforeEach(async () => {
    display.mockClear();
    (await import('$lib/services/service-provider')).setupServiceProvider();
    (await import('$lib/services/browser-app-services')).setupBrowserAppServices();
  });
  afterEach(async () => {
    if (app) await unmount(app);
    app = undefined;
    document.body.innerHTML = '';
  });

  async function openMediaManager(files: IHarmonyResource[], status = ConnectionStatus.Online, filesAfterUpload = files) {
    const mediaFilesService = {
      allResources: vi.fn(() => Promise.resolve(files)),
      uploadPendingResources: vi.fn(() => {
        files = filesAfterUpload;
        return Promise.resolve(status);
      }),
    } as unknown as IMediaFilesServiceJsInvokable;
    const host = (await import('./test/MediaManagerHost.svelte')).default;
    app = mount(host, {target: document.body, props: {mediaFilesService}});
    await vi.waitFor(() => expect(document.querySelectorAll('li')).toHaveLength(files.length));
    flushSync();
  }

  function uploadButton(): HTMLButtonElement {
    return [...document.querySelectorAll('button')].find(b => b.textContent?.includes('Upload pending'))!;
  }

  it.each([
    [ConnectionStatus.Online, 'Uploaded pending files'],
    [ConnectionStatus.NoServer, `Nothing was uploaded: this project isn't on Lexbox`],
    [ConnectionStatus.Offline, `Nothing was uploaded: couldn't connect to the server`],
    [ConnectionStatus.NotLoggedIn, 'Nothing was uploaded: you are not logged in'],
    [ConnectionStatus.Unknown, `Nothing was uploaded: couldn't connect to the server`],
  ])('says what happened to the files when the connection is %s', async (status, message) => {
    await openMediaManager([localFile], status, [{...localFile, remote: status === ConnectionStatus.Online}]);
    uploadButton().click();
    await vi.waitFor(() => expect(display).toHaveBeenCalledOnce());
    expect(display.mock.calls[0][0]).toBe(message);
  }, 60_000);

  it('says that a file was left out, because it is damaged or missing', async () => {
    await openMediaManager([localFile]);
    uploadButton().click();
    await vi.waitFor(() => expect(display).toHaveBeenCalledOnce());
    expect(display.mock.calls[0][0]).toBe("1 file wasn't uploaded, because it is damaged or missing on this device.");
  }, 60_000);

  it('offers the upload only when a file on this device is not on the server', async () => {
    await openMediaManager([uploadedFile, remoteFile]);
    expect(uploadButton().disabled).toBe(true);
    await unmount(app!);
    await openMediaManager([uploadedFile, localFile]);
    expect(uploadButton().disabled).toBe(false);
  }, 60_000);
});
