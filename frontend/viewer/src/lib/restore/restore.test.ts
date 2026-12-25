import {afterEach, beforeAll, beforeEach, describe, expect, it, vi} from 'vitest';
import {flushSync, mount, unmount} from 'svelte';
import {LeftOutPartKind, type IEntry, type IRestoredEntry} from '$lib/dotnet-types';

vi.stubGlobal('matchMedia', (query: string) => ({
  matches: false, media: query, onchange: null,
  addEventListener: () => {}, removeEventListener: () => {}, addListener: () => {}, removeListener: () => {}, dispatchEvent: () => false,
}));

describe('restoring a deleted entry', () => {
  let app: ReturnType<typeof mount> | undefined;
  // Imported after the stub above; slow the first time
  beforeAll(() => import('./test/RestoreHost.svelte'), 30_000);
  beforeEach(async () => {
    window.history.replaceState({}, '', '/project/test/activity');
    (await import('$lib/services/service-provider')).setupServiceProvider();
    (await import('$lib/services/browser-app-services')).setupBrowserAppServices();
  });
  afterEach(async () => {
    if (app) await unmount(app);
    app = undefined;
    document.body.innerHTML = '';
    vi.restoreAllMocks();
  });

  async function show({write = true, deletionSynced = false, projectType = 'crdt', leftOut = []}: {
    write?: boolean;
    deletionSynced?: boolean;
    projectType?: 'crdt' | 'fwdata';
    leftOut?: IRestoredEntry['leftOut'];
  } = {}) {
    const restoreEntry = vi.fn((_: string) => Promise.resolve({entry: {} as IEntry, leftOut}));
    const host = (await import('./test/RestoreHost.svelte')).default;
    app = mount(host, {target: document.body, props: {restoreEntry, write, deletionSynced, projectType}});
    flushSync();
    return restoreEntry;
  }

  function button(name: string) {
    return [...document.querySelectorAll('button')].find(b => (b.ariaLabel ?? b.textContent)?.trim() === name);
  }

  it('opens the entry after restoring it from the activity list', async () => {
    const restoreEntry = await show();
    button('Restore: apple')!.click();
    await vi.waitFor(() => expect(window.location.href).toContain('/project/test/browse?entryId=entry-id&entryOpen=true'));
    expect(restoreEntry).toHaveBeenCalledExactlyOnceWith('entry-id');
  });

  it('names what could not come back', async () => {
    const notifications = await import('$lib/notifications/notifications');
    const display = vi.spyOn(notifications.AppNotification, 'display').mockReturnValue();
    await show({leftOut: [{kind: LeftOutPartKind.Publication, name: 'Main'}, {kind: LeftOutPartKind.Component}]});
    button('Restore: apple')!.click();
    await vi.waitFor(() => expect(display).toHaveBeenCalledWith(
      'Restored without these, because they no longer exist:',
      expect.objectContaining({description: 'Publication: Main\nComponent: Untitled'}),
    ));
  });

  it('warns about FieldWorks only once the deletion has left this device', async () => {
    await show({deletionSynced: true});
    await vi.waitFor(() => expect(button('Restore')).toBeDefined());
    expect(document.body.textContent).toContain('may be gone');
    await unmount(app!);
    document.body.innerHTML = '';
    await show({deletionSynced: false});
    await vi.waitFor(() => expect(button('Restore')).toBeDefined());
    expect(document.body.textContent).not.toContain('may be gone');
  });

  it('says beside the button what cannot come back in a FieldWorks project', async () => {
    await show({projectType: 'fwdata'});
    await vi.waitFor(() => expect(button('Restore')).toBeDefined());
    const describedby = button('Restore')!.getAttribute('aria-describedby');
    expect(describedby).toBeTruthy();
    expect(document.getElementById(describedby!)?.textContent).toContain("can't come back");
    expect(document.body.textContent).not.toContain('may be gone');
  });

  it('says the entry was deleted without offering Restore to people who cannot edit', async () => {
    await show({write: false, deletionSynced: true});
    await vi.waitFor(() => expect(document.body.textContent).toMatch(/This \w+ was deleted/));
    await new Promise(resolve => setTimeout(resolve, 20));
    expect(button('Restore')).toBeUndefined();
    expect(document.body.textContent).not.toContain('may be gone');
    await unmount(app!);
    document.body.innerHTML = '';
    await show({write: false, projectType: 'fwdata'});
    await vi.waitFor(() => expect(document.body.textContent).toMatch(/This \w+ was deleted/));
    await new Promise(resolve => setTimeout(resolve, 20));
    expect(document.body.textContent).not.toContain("can't come back");
  });
});
