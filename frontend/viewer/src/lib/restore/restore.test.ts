import {afterEach, beforeAll, beforeEach, describe, expect, it, vi} from 'vitest';
import {flushSync, mount, unmount} from 'svelte';
import {LeftOutPartKind, type IEntry, type IRestoredEntry, type IWritingSystem} from '$lib/dotnet-types';
import type {ProjectEventBus} from '$lib/services/event-bus';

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
    const known = {id: 'entry-id', components: [] as unknown[], complexForms: [] as unknown[], variantOf: [] as unknown[], variants: [] as unknown[], senses: [] as unknown[]} as IEntry;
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

  it('adds a FieldWorks entry again without its links to what is gone, variants included, and names them', async () => {
    const {toast} = await import('svelte-sonner');
    const notifications = await import('$lib/notifications/notifications');
    const display = vi.spyOn(notifications.AppNotification, 'display').mockReturnValue();
    const live = {id: 'live', senses: [{id: 'live-sense'}]} as IEntry;
    const known = {
      id: 'entry-id', components: [] as unknown[], complexForms: [] as unknown[], senses: [] as unknown[],
      variantOf: [
        {mainEntryId: 'live', mainHeadword: 'pear'},
        {mainEntryId: 'live', mainSenseId: 'live-sense', mainHeadword: 'pear'},
        {mainEntryId: 'live', mainSenseId: 'gone-sense', mainHeadword: 'plum'},
        {mainEntryId: 'gone', mainHeadword: 'fig'},
      ],
      variants: [{variantEntryId: 'live'}, {variantEntryId: 'gone', variantHeadword: 'date'}],
    } as IEntry;
    const api = {
      getEntry: vi.fn((id: string) => Promise.resolve((id === 'live' ? live : undefined) as IEntry)),
      createEntry: vi.fn((entry: IEntry) => Promise.resolve(entry)),
    };
    api.getEntry.mockResolvedValueOnce(known);
    app = mount((await import('./test/NoticeHost.svelte')).default, {target: document.body, props: {api}});
    (await (app as {notice: {prepare: (id: string, headword: string) => Promise<() => void>}}).notice.prepare('entry-id', 'apple'))();
    const shown = toast.getActiveToasts().find(({title}) => typeof title === 'string' && title.includes('apple'))!;
    (shown.action as {onClick: (e: unknown) => void}).onClick({preventDefault: () => {}});

    await vi.waitFor(() => expect(api.createEntry).toHaveBeenCalled());
    expect(api.createEntry.mock.calls[0][0]).toEqual({...known, variantOf: known.variantOf.slice(0, 2), variants: known.variants.slice(0, 1)});
    await vi.waitFor(() => expect(display).toHaveBeenCalledWith(
      'Restored without these, because they no longer exist:',
      expect.objectContaining({description: 'Variant of: plum\nVariant of: fig\nVariant: date'}),
    ));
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

  describe('the notice about a deleted entry', () => {
    type Deletion = Promise<() => void>;

    async function open({hasHistory = false} = {}) {
      const {toast} = await import('svelte-sonner');
      toast.dismiss();
      const live = new Set<string>();
      const api = {
        getEntry: vi.fn((id: string) => Promise.resolve((live.has(id) ? {id} : undefined) as IEntry)),
        createEntry: vi.fn((entry: IEntry) => Promise.resolve(entry)),
      };
      app = mount((await import('./test/NoticeHost.svelte')).default, {target: document.body, props: {api, hasHistory}});
      const {notice, eventBus} = app as unknown as {
        notice: {prepare: (id: string, headword: string) => Deletion};
        eventBus: ProjectEventBus;
      };
      const notices = () => toast.getActiveToasts().map(({title}) => title as string).filter(title => title.includes('was deleted'));
      return {api, notice, eventBus, notices, live};
    }

    it('is replaced when another entry is deleted that Activity can restore too', async () => {
      const {notice, notices} = await open({hasHistory: true});
      (await notice.prepare('one', 'plum'))();
      (await notice.prepare('two', 'fig'))();
      expect(notices()).toEqual([expect.stringContaining('fig')]);
    });

    it('stays when another entry is deleted in a FieldWorks project, where it is the only way back', async () => {
      const {toast} = await import('svelte-sonner');
      const {api, notice, notices} = await open();
      api.getEntry.mockResolvedValueOnce({id: 'one', components: [], complexForms: [], variantOf: [], variants: [], senses: []} as unknown as IEntry);
      (await notice.prepare('one', 'plum'))();
      (await notice.prepare('two', 'fig'))();
      expect(notices()).toEqual([expect.stringContaining('fig'), expect.stringContaining('plum')]);
      // Said once, so that they fit on a phone
      expect(toast.getActiveToasts().map(({description}) => !!description)).toEqual([false, true]);

      const [, first] = toast.getActiveToasts();
      (first.action as {onClick: (e: unknown) => void}).onClick({preventDefault: () => {}});
      await vi.waitFor(() => expect(notices()).toEqual([expect.stringContaining('fig')]));
      expect(api.createEntry).toHaveBeenCalledOnce();
    });

    it.each(['restored', 'deleted and restored'])('goes when a sync brings its entry back, %s', async (how) => {
      const {api, notice, eventBus, notices, live} = await open();
      (await notice.prepare('one', 'plum'))();
      api.getEntry.mockClear();
      // The deletion itself leaves the entry deleted
      eventBus.notifyEntryDeleted('one');
      await vi.waitFor(() => expect(api.getEntry).toHaveBeenCalledExactlyOnceWith('one'));
      await new Promise(resolve => setTimeout(resolve));
      expect(notices()).toHaveLength(1);

      live.add('one');
      if (how === 'restored') eventBus.notifyEntryUpdated({id: 'one'} as IEntry);
      else eventBus.notifyEntryDeleted('one');
      await vi.waitFor(() => expect(notices()).toHaveLength(0));
    });

    it('stays when its entry was deleted again while looking whether it is back', async () => {
      const {api, notice, eventBus, notices} = await open();
      (await notice.prepare('one', 'plum'))();
      const showAgain = await notice.prepare('one', 'plum');
      let answer!: (entry: IEntry) => void;
      api.getEntry.mockClear().mockReturnValueOnce(new Promise(resolve => answer = resolve));
      eventBus.notifyEntryUpdated({id: 'one'} as IEntry);
      await vi.waitFor(() => expect(api.getEntry).toHaveBeenCalledOnce());
      showAgain();
      answer({id: 'one'} as IEntry);
      await new Promise(resolve => setTimeout(resolve));
      expect(notices()).toHaveLength(1);
    });

    it('goes with its project, and never appears for one that was closed during the deletion', async () => {
      const {notice, notices} = await open();
      (await notice.prepare('one', 'plum'))();
      const showLate = await notice.prepare('two', 'fig');
      await unmount(app!);
      app = undefined;
      expect(notices()).toHaveLength(0);
      showLate();
      expect(notices()).toHaveLength(0);

      // Also when another project is open by then
      const next = await open();
      showLate();
      expect(next.notices()).toHaveLength(0);
    });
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
    const known = {id: 'entry-id', components, complexForms, variantOf: [], variants: [], senses: []} as unknown as IEntry;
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

  it('leaves what was moved to another FieldWorks entry there, and says so', async () => {
    const {toast} = await import('svelte-sonner');
    const sense = (id: string) => ({
      id, gloss: {en: id}, definition: {},
      exampleSentences: [{id: `${id} moved`, sentence: {en: `${id} example`}, translations: []}, {id: `${id} stays`, sentence: {}, translations: []}],
      pictures: [{id: `${id} moved`, caption: {en: `${id} picture`}}],
    });
    const known = {id: 'entry-id', components: [], complexForms: [], variantOf: [], variants: [], senses: [sense('moved'), sense('stays')]} as unknown as IEntry;
    const [, stays] = known.senses;
    const restored = {...known, senses: [{...stays, exampleSentences: [stays.exampleSentences[1]], pictures: []}]};
    const en = {wsId: 'en', isAudio: false} as IWritingSystem;
    const api = {
      getWritingSystems: () => Promise.resolve({vernacular: [en], analysis: [en]}),
      getEntry: vi.fn((_: string) => Promise.resolve<IEntry>(undefined!)),
      createEntry: vi.fn(() => Promise.resolve(restored)),
    };
    api.getEntry.mockResolvedValueOnce(known);
    app = mount((await import('./test/NoticeHost.svelte')).default, {target: document.body, props: {api}});
    (await (app as {notice: {prepare: (id: string, headword: string) => Promise<() => void>}}).notice.prepare('entry-id', 'quince'))();
    const shown = toast.getActiveToasts().find(({title}) => typeof title === 'string' && title.includes('quince'))!;
    (shown.action as {onClick: (e: unknown) => void}).onClick({preventDefault: () => {}});

    await vi.waitFor(() => expect(toast.getActiveToasts()).toContainEqual(expect.objectContaining({
      title: expect.stringMatching(/^Restored without these, because they are in another \w+ now:$/) as string,
      description: expect.stringMatching(/^\w+: moved\nExample sentence: stays example\nPicture: stays picture$/) as string,
    })));
    expect(api.createEntry).toHaveBeenCalledExactlyOnceWith(known, expect.objectContaining({leaveOutExistingParts: true}));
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
