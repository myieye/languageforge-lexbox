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

  it('adds a FieldWorks entry again from what was known before the deletion, once, and tries again after a failure', async () => {
    const {toast} = await import('svelte-sonner');
    const api = {
      getEntry: vi.fn((_: string) => Promise.resolve<IEntry>(undefined!)),
      createEntry: vi.fn((entry: IEntry) => Promise.resolve(entry)),
    };
    const known = {id: 'entry-id', components: [] as unknown[], complexForms: [] as unknown[]} as IEntry;
    api.getEntry.mockResolvedValueOnce(known);
    app = mount((await import('./test/NoticeHost.svelte')).default, {target: document.body, props: {api}});
    const show = await (app as {notice: {prepare: (id: string, headword: string) => Promise<() => void>}}).notice.prepare('entry-id', 'apple');
    show();
    const [shown] = toast.getActiveToasts();
    expect(shown.title).toContain('apple');
    expect(shown.description).toContain("can't come back");

    const rejected = vi.fn((reason: unknown) => String(reason));
    process.once('unhandledRejection', rejected);
    api.createEntry.mockRejectedValueOnce(new Error('locked'));
    const press = () => (shown.action as {onClick: (e: unknown) => void}).onClick({preventDefault: () => {}});
    press();
    press();
    await vi.waitFor(() => expect(rejected).toHaveBeenCalled());
    expect(toast.getActiveToasts().some(t => t.id === shown.id)).toBe(true);
    press();
    await vi.waitFor(() => expect(toast.getActiveToasts().some(t => t.id === shown.id)).toBe(false));
    expect(api.createEntry.mock.calls.map(([entry]) => entry)).toEqual([known, known]);
  });

  it('keeps one notice for an entry that was deleted again, and leaves an entry alone that is already back', async () => {
    const {toast} = await import('svelte-sonner');
    const live = {id: 'entry-id'} as IEntry;
    const api = {getEntry: vi.fn(() => Promise.resolve(live)), createEntry: vi.fn((entry: IEntry) => Promise.resolve(entry))};
    app = mount((await import('./test/NoticeHost.svelte')).default, {target: document.body, props: {api}});
    const {notice} = app as {notice: {prepare: (id: string, headword: string) => Promise<() => void>}};
    const deletedNotices = () => toast.getActiveToasts().filter(({title}) => typeof title === 'string' && title.includes('was deleted'));
    // In between, somebody else restored it
    for (let i = 0; i < 2; i++) (await notice.prepare('entry-id', 'pear'))();
    expect(deletedNotices()).toHaveLength(1);

    (deletedNotices()[0].action as {onClick: (e: unknown) => void}).onClick({preventDefault: () => {}});
    await vi.waitFor(() => expect(deletedNotices()).toHaveLength(0));
    expect(api.createEntry).not.toHaveBeenCalled();
  });

  it('brings a FieldWorks entry back without its links to what is gone, and says so', async () => {
    const {toast} = await import('svelte-sonner');
    const link = {id: 'link', complexFormEntryId: 'entry-id', componentEntryId: 'other'};
    const components = [
      {...link, componentHeadword: 'kept'},
      {...link, componentSenseId: 'kept-sense', componentHeadword: 'kept sense'},
      {...link, componentSenseId: 'gone-sense', componentHeadword: 'gone sense'},
      {...link, componentEntryId: 'gone', componentHeadword: 'gone word'},
    ];
    const complexForms = [
      {...link, componentEntryId: 'entry-id', complexFormEntryId: 'gone', complexFormHeadword: 'gone compound'},
      {...link, componentEntryId: 'entry-id', complexFormEntryId: 'other', complexFormHeadword: 'kept compound'},
    ];
    const known = {id: 'entry-id', components, complexForms} as unknown as IEntry;
    const other = {id: 'other', senses: [{id: 'kept-sense'}]} as unknown as IEntry;
    const api = {
      getEntry: vi.fn((id: string) => Promise.resolve<IEntry>(id === 'other' ? other : undefined!)),
      createEntry: vi.fn((entry: IEntry) => Promise.resolve(entry)),
    };
    api.getEntry.mockResolvedValueOnce(known);
    app = mount((await import('./test/NoticeHost.svelte')).default, {target: document.body, props: {api}});
    (await (app as {notice: {prepare: (id: string, headword: string) => Promise<() => void>}}).notice.prepare('entry-id', 'plum'))();
    const shown = toast.getActiveToasts().find(({title}) => typeof title === 'string' && title.includes('plum'))!;
    (shown.action as {onClick: (e: unknown) => void}).onClick({preventDefault: () => {}});

    await vi.waitFor(() => expect(api.createEntry).toHaveBeenCalledExactlyOnceWith(
      {...known, components: components.slice(0, 2), complexForms: [complexForms[1]]}, expect.anything()));
    await vi.waitFor(() => expect(toast.getActiveToasts().map(t => t.description))
      .toContainEqual(expect.stringMatching(/^Component: gone sense\nComponent: gone word\n.+: gone compound$/)));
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
