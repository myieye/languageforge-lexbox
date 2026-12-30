import {beforeEach, describe, expect, it, vi} from 'vitest';
import {DotnetService, ViewBase, type IProjectModel} from '$lib/dotnet-types';
import {FW_CLASSIC_VIEW, FW_LITE_VIEW} from '$lib/views/view-data';
import {StartView} from './start-view.svelte';

const {services} = vi.hoisted(() => ({services: new Map<string, unknown>()}));
vi.mock('$lib/services/service-provider', () => ({tryUseService: (key: string) => services.get(key)}));

let device: Record<string, string>;
const localProjects = vi.fn<() => Promise<Partial<IProjectModel>[]>>();

beforeEach(() => {
  device = {};
  localStorage.clear();
  localProjects.mockReset().mockResolvedValue([]);
  services.clear();
  services.set(DotnetService.CombinedProjectsService, {localProjects});
  services.set(DotnetService.PreferencesService, {
    get: (key: string) => Promise.resolve(device[key]),
    set: (key: string, value: string) => Promise.resolve(void (device[key] = value)),
  });
});

async function startApp(): Promise<StartView> {
  const startView = new StartView();
  await startView.load();
  return startView;
}

async function openProject(): Promise<StartView> {
  const startView = await startApp();
  await startView.askOnce();
  return startView;
}

describe('who is asked', () => {
  it('somebody who has never used the app', async () => {
    expect((await startApp()).asking).toBe(true);
  });

  it('somebody whose computer only has FieldWorks projects', async () => {
    localProjects.mockResolvedValue([{crdt: false, fwdata: true}]);
    expect((await startApp()).asking).toBe(true);
  });

  it.each([
    ['has opened a page before', () => device.AppLastUrl = '/project/qaa/browse'],
    ['has a project', () => localProjects.mockResolvedValue([{crdt: true}])],
    ['has only opened FieldWorks projects, before the last page was stored', () => {
      localStorage.setItem('currentView', 'FieldWorks');
      localProjects.mockResolvedValue([{crdt: false, fwdata: true}]);
    }],
  ])('nobody who %s, not even after deleting everything', async (_, use) => {
    use();
    expect((await startApp()).asking).toBe(false);
    delete device.AppLastUrl;
    localStorage.clear();
    localProjects.mockResolvedValue([]);
    expect((await startApp()).asking).toBe(false);
  });

  it('somebody new who downloads a project before choosing', async () => {
    await startApp();
    device.AppLastUrl = '/project/qaa/browse';
    localProjects.mockResolvedValue([{crdt: true}]);
    expect((await startApp()).asking).toBe(true);
  });

  it('nobody when it can\'t be found out, and that isn\'t remembered', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {});
    localProjects.mockRejectedValue(new Error('no'));
    expect((await startApp()).asking).toBe(false);
    services.delete(DotnetService.CombinedProjectsService);
    expect((await startApp()).asking).toBe(false);
    services.delete(DotnetService.PreferencesService);
    expect((await startApp()).asking).toBe(false);
    expect(device).toEqual({});
  });
});

describe('how long it asks', () => {
  it('for three openings of a project, also in one session', async () => {
    const startView = await startApp();
    for (const asks of [true, true, true, false]) expect(await startView.askOnce()).toBe(asks);
    expect((await startApp()).asking).toBe(false);
  });

  it('can still be answered in the last opening', async () => {
    let startView = await startApp();
    await startView.askOnce();
    await startView.askOnce();
    startView = await startApp();
    expect(await startView.askOnce()).toBe(true);
    expect(startView.asking).toBe(true);
    await startView.answer(FW_CLASSIC_VIEW);
    expect((await startApp()).view).toBe(ViewBase.FieldWorks);
  });

  it('until it is closed', async () => {
    await (await startApp()).close();
    const startView = await startApp();
    expect(await startView.askOnce()).toBe(false);
    expect(startView.view).toBeUndefined();
  });
});

describe('answer', () => {
  it.each([[FW_LITE_VIEW, ViewBase.FwLite], [FW_CLASSIC_VIEW, ViewBase.FieldWorks]])('remembers a built-in view', async (view, expected) => {
    await (await openProject()).answer(view);
    const startView = await startApp();
    expect(startView.view).toBe(expected);
    expect(startView.asking).toBe(false);
  });

  it('ends the question with a custom view, which says nothing about other projects', async () => {
    const startView = await openProject();
    await startView.answer({...FW_CLASSIC_VIEW, id: '5f0c1f0e-7f39-4d5e-8a55-0d3f5a0c9b11'});
    expect(startView.asking).toBe(false);
    expect(startView.view).toBeUndefined();
  });

  it('only counts while the question is open', async () => {
    const startView = await openProject();
    await startView.answer(FW_LITE_VIEW);
    await startView.answer(FW_CLASSIC_VIEW);
    expect(startView.view).toBe(ViewBase.FwLite);
  });

  it('doesn\'t count without the question on the screen, as in Paratext or after the last opening that asks', async () => {
    let startView = await startApp();
    await startView.answer(FW_CLASSIC_VIEW);
    expect(startView.view).toBeUndefined();
    expect((await startApp()).asking).toBe(true);

    startView = await openProject();
    for (const asks of [true, true, false]) expect(await startView.askOnce()).toBe(asks);
    await startView.answer(FW_CLASSIC_VIEW);
    expect(startView.view).toBeUndefined();
    expect((await startApp()).view).toBeUndefined();
  });

  it('never changes the view of somebody who used the app before', async () => {
    device.AppLastUrl = '/';
    const startView = await openProject();
    await startView.answer(FW_CLASSIC_VIEW);
    expect((await startApp()).view).toBeUndefined();
  });
});

describe('with two windows', () => {
  async function answerInOther(): Promise<StartView> {
    const window = await openProject();
    await (await openProject()).answer(FW_CLASSIC_VIEW);
    return window;
  }

  it('doesn\'t ask in one what was answered in the other', async () => {
    const window = await answerInOther();
    expect(await window.askOnce()).toBe(false);
    expect(window.view).toBe(ViewBase.FieldWorks);
    expect((await startApp()).view).toBe(ViewBase.FieldWorks);
  });

  it('keeps the first answer', async () => {
    const window = await answerInOther();
    await window.answer(FW_LITE_VIEW);
    expect(window.view).toBe(ViewBase.FieldWorks);
    expect((await startApp()).view).toBe(ViewBase.FieldWorks);
  });

  it('keeps the answer when the card in the other window is closed, and changes no view there', async () => {
    const window = await answerInOther();
    await window.close();
    expect(window.asking).toBe(false);
    expect(window.view).toBeUndefined();
    expect((await startApp()).view).toBe(ViewBase.FieldWorks);
  });
});

it('counts for the session when nothing can be stored', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => {});
  services.set(DotnetService.PreferencesService, {
    get: () => Promise.resolve(undefined),
    set: () => Promise.reject(new Error('full')),
  });
  const startView = await startApp();
  expect(await startView.askOnce()).toBe(true);
  await startView.answer(FW_CLASSIC_VIEW);
  expect(startView.view).toBe(ViewBase.FieldWorks);
  expect(await startView.askOnce()).toBe(false);
});
