import {ViewBase, type ICustomFieldDefinition, type ICustomView, type IMiniLcmJsInvokable} from '$lib/dotnet-types';
import type {IPreferencesService} from '$lib/dotnet-types/generated-types/FwLiteShared/Services';
import {startView} from '$lib/first-start/start-view.svelte';
import {ProjectStorage} from '$lib/storage/project-storage.svelte';
import {CustomFieldService} from '$project/data/custom-field-service.svelte';
import type {EventBus} from '$lib/services/event-bus';
import {CustomViewService} from '$project/data/custom-view-service.svelte';
import {ProjectContext} from '$project/project-context.svelte';
import {flushSync} from 'svelte';
import {afterEach, describe, expect, it, vi} from 'vitest';
import {FW_CLASSIC_VIEW, FW_LITE_VIEW} from './view-data';
import {ViewService} from './view-service.svelte';

const LITE = FW_LITE_VIEW.id;
const CLASSIC = FW_CLASSIC_VIEW.id;
const storageKey = 'project:test:currentView';

function customView(id: string): ICustomView {
  return {id, name: id, base: ViewBase.FwLite, entryFields: [{fieldId: 'lexemeForm'}], senseFields: [], exampleFields: []};
}

type Loads = 'features' | 'choice' | 'views' | 'default';

/** One project on one device. `api` and `stored` outlive the opened project */
class TestProject {
  customViews: ICustomView[] = [];
  defaultView: string | null = null;
  stored = new Map<string, string>();
  hasCustomViews = true;
  projectType?: 'crdt' | 'fwdata';
  wait: (load: Loads) => Promise<void> = () => Promise.resolve();
  getDefaultView = vi.fn(async () => {
    await this.wait('default');
    return this.defaultView ?? undefined;
  });
  getCustomFieldDefinitions = vi.fn(() => Promise.resolve<ICustomFieldDefinition[]>([]));
  #close?: () => void;

  api = {
    supportedFeatures: async () => {
      await this.wait('features');
      return {customViews: this.hasCustomViews};
    },
    getCustomViews: async () => {
      await this.wait('views');
      return this.customViews;
    },
    getDefaultView: () => this.getDefaultView(),
    getCustomFieldDefinitions: () => this.getCustomFieldDefinitions(),
    setDefaultView: (id: string) => {
      this.defaultView = id;
      return Promise.resolve();
    },
  } as unknown as IMiniLcmJsInvokable;

  preferences = {
    get: async (key: string) => {
      await this.wait('choice');
      return this.stored.get(key);
    },
    set: (key: string, value: string) => Promise.resolve(void this.stored.set(key, value)),
    remove: (key: string) => Promise.resolve(void this.stored.delete(key)),
  } as unknown as IPreferencesService;

  get choice(): string | undefined {
    return this.stored.get(storageKey);
  }

  start(): {views: ViewService; customViews: CustomViewService} {
    this.close();
    let views!: ViewService;
    let customViews!: CustomViewService;
    this.#close = $effect.root(() => {
      const context = new ProjectContext({api: this.api, projectName: 'test', projectCode: 'test', projectType: this.projectType});
      customViews = new CustomViewService(context);
      const customFields = new CustomFieldService(context, {onCustomFieldsChanged: () => () => {}} as unknown as EventBus);
      views = new ViewService(customViews, customFields, new ProjectStorage('test', this.preferences));
      $effect.pre(() => views.openWhenLoaded());
    });
    return {views, customViews};
  }

  async open(): Promise<ViewService> {
    const {views} = this.start();
    await vi.waitFor(() => expect(views.ready).toBe(true));
    return views;
  }

  close() {
    this.#close?.();
    this.#close = undefined;
  }
}

async function settle() {
  await new Promise((resolve) => setTimeout(resolve, 5));
  flushSync();
}

let project: TestProject;
function setup(values: Partial<Pick<TestProject, 'customViews' | 'defaultView' | 'hasCustomViews' | 'projectType'>> & {choice?: string} = {}) {
  project = new TestProject();
  const {choice, ...rest} = values;
  Object.assign(project, rest);
  if (choice) project.stored.set(storageKey, choice);
  return project;
}
afterEach(() => project?.close());

describe('opening a project', () => {
  it.each([
    ['the default', {defaultView: CLASSIC}, CLASSIC],
    ['a custom default', {defaultView: 'custom', customViews: [customView('custom')]}, 'custom'],
    ['the own choice rather than the default', {defaultView: CLASSIC, choice: LITE}, LITE],
    ['the default when the chosen view was deleted', {defaultView: CLASSIC, choice: 'gone'}, CLASSIC],
    ['Lite when the default was deleted', {defaultView: 'gone'}, LITE],
    ['Lite without a default', {}, LITE],
  ])('shows %s', async (_, values, expected) => {
    expect((await setup(values).open()).currentView.id).toBe(expected);
  });

  it('forgets a Lite from before there were defaults, so that the first default counts', async () => {
    setup({choice: LITE});
    await project.open();
    expect(project.choice).toBeUndefined();
    project.defaultView = CLASSIC;
    expect((await project.open()).currentView.id).toBe(CLASSIC);
  });

  const loads: Loads[] = ['features', 'choice', 'views', 'default'];
  function orders(items: Loads[]): Loads[][] {
    return items.length <= 1 ? [items] : items.flatMap((first) => orders(items.filter((i) => i !== first)).map((rest) => [first, ...rest]));
  }
  it.each(orders(loads).map((order) => [order.join(', '), order] as const))('never shows another view first when these arrive in the order %s', async (_, order) => {
    setup({defaultView: 'custom', customViews: [customView('custom')]});
    const release: Partial<Record<Loads, () => void>> = {};
    const waiting = Object.fromEntries(loads.map((load) => [load, new Promise<void>((resolve) => (release[load] = resolve))])) as Record<Loads, Promise<void>>;
    project.wait = (load) => waiting[load];
    const {views} = project.start();
    for (const [i, load] of order.entries()) {
      await settle();
      expect(views.ready, `before ${load}`).toBe(false);
      release[load]!();
      await settle();
      if (i === order.length - 1) expect(views.ready).toBe(true);
    }
    expect(views.currentView.id).toBe('custom');
  });

  it('waits for the custom fields, so that they don\'t push others away in an open word', async () => {
    setup();
    let arrive!: () => void;
    project.getCustomFieldDefinitions.mockReturnValue(new Promise((resolve) => (arrive = () => resolve([]))));
    const {views} = project.start();
    await settle();
    expect(views.ready).toBe(false);
    arrive();
    await vi.waitFor(() => expect(views.ready).toBe(true));
  });

  it('waits for the view that somebody chose for the device', async () => {
    let loading = $state(true);
    const spies = [
      vi.spyOn(startView, 'loading', 'get').mockImplementation(() => loading),
      vi.spyOn(startView, 'view', 'get').mockImplementation(() => loading ? undefined : ViewBase.FieldWorks),
    ];
    setup();
    const {views} = project.start();
    await settle();
    expect(views.ready).toBe(false);
    loading = false;
    await settle();
    expect(views.ready).toBe(true);
    expect(views.currentView.id).toBe(CLASSIC);
    for (const spy of spies) spy.mockRestore();
  });

  it('keeps a custom field read-only in a view that says so', async () => {
    setup({defaultView: 'custom', customViews: [{...customView('custom'), entryFields: [{fieldId: 'custom-a', isReadOnly: true}, {fieldId: 'custom-b'}]}]});
    const field = {class: 'LexEntry', type: 'MultiUnicode', name: 'Field', label: 'Field', wsSelector: -3, valuesAreSynced: true};
    project.getCustomFieldDefinitions.mockResolvedValue([{...field, id: 'a'}, {...field, id: 'b'}]);
    const fields = (await project.open()).currentView.entryFields;
    expect(fields.filter(f => String(f.fieldId).startsWith('custom-')).map(f => !!f.isReadOnly)).toEqual([true, false]);
  });

  it('opens without the custom fields when they can\'t be loaded', async () => {
    setup({defaultView: CLASSIC});
    project.getCustomFieldDefinitions.mockRejectedValue(new Error('offline'));
    expect((await project.open()).currentView.id).toBe(CLASSIC);
  });

  it.each(loads)('opens with Lite when loading the %s fails, and keeps the choice', async (failing) => {
    setup({choice: failing === 'choice' ? undefined : 'custom', customViews: [customView('custom')]});
    if (failing === 'default') project.stored.set(storageKey, LITE);
    project.wait = (load) => (load === failing ? Promise.reject(new Error('offline')) : Promise.resolve());
    const before = project.choice;
    // The storage passes its error on
    function ignore() {}
    process.on('unhandledRejection', ignore);
    const views = await project.open();
    process.off('unhandledRejection', ignore);
    expect(views.currentView.id).toBe(LITE);
    expect(project.choice).toBe(before);
  });

  it('asks a FieldWorks project for no default, and keeps the choice it shares with a Lexbox project', async () => {
    setup({hasCustomViews: false, defaultView: CLASSIC, choice: LITE});
    const views = await project.open();
    expect(views.currentView.id).toBe(LITE);
    views.selectView(CLASSIC);
    views.selectView(LITE);
    await settle();
    expect(project.choice).toBe(LITE);
    expect(project.getDefaultView).not.toHaveBeenCalled();
  });

  it.each([['crdt', CLASSIC], ['fwdata', LITE]] as const)('knows the view of a %s project without waiting for its features', async (projectType, expected) => {
    setup({projectType, defaultView: CLASSIC});
    project.wait = (load) => (load === 'features' ? new Promise(() => {}) : Promise.resolve());
    expect((await project.open()).currentView.id).toBe(expected);
    expect(project.getDefaultView).toHaveBeenCalledTimes(projectType === 'crdt' ? 1 : 0);
  });
});

describe('an open project', () => {
  it('stays as it is when the default changes, and follows at the next opening', async () => {
    setup({defaultView: LITE});
    const {views, customViews} = project.start();
    await vi.waitFor(() => expect(views.ready).toBe(true));
    await customViews.setDefaultView(CLASSIC);
    expect(views.defaultView?.id).toBe(CLASSIC);
    expect(views.currentView.id).toBe(LITE);
    expect(project.choice).toBeUndefined();
    expect((await project.open()).currentView.id).toBe(CLASSIC);
  });

  it('shows Lite when its view is deleted, and doesn\'t move again when another default is set', async () => {
    setup({defaultView: 'custom', customViews: [customView('custom')]});
    const {views, customViews} = project.start();
    await vi.waitFor(() => expect(views.ready).toBe(true));
    project.customViews = [];
    await customViews.refresh();
    expect(views.currentView.id).toBe(LITE);
    await customViews.setDefaultView(CLASSIC);
    expect(views.currentView.id).toBe(LITE);
  });

  it('keeps a pick that was made while it was loading', async () => {
    setup({defaultView: LITE, choice: LITE});
    const {views} = project.start();
    views.selectView(CLASSIC);
    await vi.waitFor(() => expect(views.ready).toBe(true));
    expect(views.currentView.id).toBe(CLASSIC);
    await settle();
    expect(project.choice).toBe(CLASSIC);
  });
});

describe('picking a view', () => {
  it('sticks when the default changes', async () => {
    setup({defaultView: LITE, customViews: [customView('custom')]});
    (await project.open()).selectView('custom');
    await settle();
    project.defaultView = CLASSIC;
    expect((await project.open()).currentView.id).toBe('custom');
  });

  it('goes back to following the project when it is the default', async () => {
    setup({defaultView: CLASSIC, choice: LITE, customViews: [customView('custom')]});
    (await project.open()).selectView(CLASSIC);
    await settle();
    expect(project.choice).toBeUndefined();
    project.defaultView = 'custom';
    expect((await project.open()).currentView.id).toBe('custom');
  });

  it('sticks when it was the default at opening but no longer is', async () => {
    setup({defaultView: CLASSIC});
    const views = await project.open();
    project.defaultView = LITE;
    views.selectView(CLASSIC);
    await settle();
    expect((await project.open()).currentView.id).toBe(CLASSIC);
  });

  it('sticks for Lite when the new default is a view that arrived after opening', async () => {
    setup();
    const views = await project.open();
    project.customViews = [customView('new')];
    project.defaultView = 'new';
    views.selectView(LITE);
    await settle();
    expect(views.views.map((v) => v.id)).not.toContain('new');
    expect((await project.open()).currentView.id).toBe(LITE);
  });

  it('keeps the last of two quick picks', async () => {
    setup({defaultView: CLASSIC});
    const views = await project.open();
    views.selectView(CLASSIC);
    views.selectView(LITE);
    await settle();
    expect(project.choice).toBe(LITE);
  });

  it('is stored when the default can\'t be read', async () => {
    setup({defaultView: CLASSIC});
    const views = await project.open();
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
    project.getDefaultView.mockRejectedValue(new Error('offline'));
    views.selectView(LITE);
    await settle();
    expect(project.choice).toBe(LITE);
    warn.mockRestore();
  });
});

describe('together with the view that somebody chose for the device', () => {
  afterEach(() => void vi.restoreAllMocks());
  function startWith(view: ViewBase) {
    vi.spyOn(startView, 'view', 'get').mockReturnValue(view);
    setup();
  }

  it('gets that view where neither they nor a manager chose', async () => {
    startWith(ViewBase.FieldWorks);
    expect((await project.open()).currentView.id).toBe(CLASSIC);
    expect(project.choice).toBeUndefined();
  });

  it('gets the view of the manager', async () => {
    startWith(ViewBase.FieldWorks);
    project.defaultView = LITE;
    expect((await project.open()).currentView.id).toBe(LITE);
  });

  it('keeps Lite in one project, although the device says Classic', async () => {
    startWith(ViewBase.FieldWorks);
    (await project.open()).selectView(LITE);
    await settle();
    expect((await project.open()).currentView.id).toBe(LITE);
    expect((await project.open()).currentView.id).toBe(LITE);
  });

  it('gets that view where the manager\'s default was deleted, or only a later version has it', async () => {
    startWith(ViewBase.FieldWorks);
    project.defaultView = 'gone';
    expect((await project.open()).currentView.id).toBe(CLASSIC);
    (await project.open()).selectView(LITE);
    await settle();
    expect((await project.open()).currentView.id).toBe(LITE);
  });

  it('gets the first default of a manager after saying Lite', async () => {
    startWith(ViewBase.FwLite);
    (await project.open()).selectView(LITE);
    await settle();
    project.defaultView = CLASSIC;
    expect((await project.open()).currentView.id).toBe(CLASSIC);
  });
});
