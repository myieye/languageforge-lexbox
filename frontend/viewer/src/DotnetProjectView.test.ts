import {afterEach, describe, expect, it, vi} from 'vitest';
import {watch} from 'runed';
import {mount, tick, unmount} from 'svelte';
import {DotnetService, ProjectDataFormat} from '$lib/dotnet-types';
import type {IProjectEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IProjectEvent';
import {FwEventType} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/FwEventType';
import {useEventBus} from '$lib/services/event-bus';
import type {IProjectServicesProvider} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IProjectServicesProvider';
import type {DotNet} from '@microsoft/dotnet-js-interop';
import type {IProjectScope} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IProjectScope';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';
import {setupServiceProvider} from '$lib/services/service-provider';
import {setupBrowserAppServices} from '$lib/services/browser-app-services';
import DotnetProjectView from './DotnetProjectView.svelte';

// The real project view needs a whole project; only what DotnetProjectView renders around it matters here.
const projectView = vi.hoisted(() => vi.fn());
vi.mock('./ProjectView.svelte', () => ({default: projectView}));
projectView.mockImplementation(() => useProjectContext());

const bringBackDrafts = vi.hoisted(() => vi.fn(() => Promise.resolve()));
vi.mock('$lib/entry-editor/kept-drafts', async (original) => ({...await original<object>(), bringBackDrafts}));

describe('DotnetProjectView', () => {
  let view: ReturnType<typeof mount> | undefined;
  afterEach(async () => {
    if (view) await unmount(view);
    document.body.innerHTML = '';
    sessionStorage.clear();
  });

  it.each(['crdt', 'fwdata'] as const)('shows "Project not found" for a %s project that no longer exists', async (type) => {
    setupServiceProvider();
    setupBrowserAppServices();
    window.lexbox.ServiceProvider.setService(DotnetService.ProjectServicesProvider, {
      openCrdtProject: () => Promise.resolve(undefined),
      openFwDataProject: () => Promise.resolve(undefined),
    } as Partial<IProjectServicesProvider> as IProjectServicesProvider);

    view = mount(DotnetProjectView, {target: document.body, props: {code: 'deleted-project', type}});

    await vi.waitFor(() => expect(document.body.textContent).toContain('Project not found'));
    expect(document.body.querySelector('button')?.textContent).toContain('Go to home screen');
  });

  function notifyDeleted(name: string) {
    useEventBus().notifyEvent({
      type: FwEventType.ProjectEvent,
      isGlobal: true,
      project: {name, dataFormat: ProjectDataFormat.Harmony},
      event: {type: FwEventType.ProjectDeleted, isGlobal: false},
    } as IProjectEvent);
  }

  function mountOpenProject(type: 'crdt' | 'fwdata') {
    const invokeMethodAsync = vi.fn(() => Promise.resolve('result'));
    // A class instance like the real one, since $state would wrap a plain object in its own proxy
    const service = new (class { invokeMethodAsync = invokeMethodAsync; })() as unknown as DotNet.DotNetObject;
    const scope: IProjectScope = {projectName: 'Open project', miniLcm: service, historyService: service, syncService: service, mediaFilesService: service,
      projectData: {lastUserId: 'user'} as IProjectScope['projectData']};
    setupServiceProvider();
    setupBrowserAppServices();
    window.lexbox.ServiceProvider.setService(DotnetService.ProjectServicesProvider, {
      openCrdtProject: () => Promise.resolve(scope),
      openFwDataProject: () => Promise.resolve(scope),
    } as Partial<IProjectServicesProvider> as IProjectServicesProvider);
    projectView.mockClear();
    view = mount(DotnetProjectView, {target: document.body, props: {code: 'open-project', type}});
    return invokeMethodAsync;
  }

  it('shows "Project not found" and sends nothing more once the open project is deleted in another window', async () => {
    const invokeMethodAsync = mountOpenProject('crdt');
    const context = projectView.mock.results[0].value as ProjectContext;
    await vi.waitFor(() => expect(context.maybeApi).toBeDefined());

    notifyDeleted('other-project');
    await new Promise(resolve => setTimeout(resolve, 50));
    expect(document.body.textContent).not.toContain('Project not found');
    invokeMethodAsync.mockClear();
    await context.api.getEntry('id');
    expect(invokeMethodAsync).toHaveBeenCalledTimes(1);

    notifyDeleted('open-project');
    await vi.waitFor(() => expect(document.body.textContent).toContain('Project not found'));
    void context.api.getEntry('id');
    void context.historyService?.getHistory('id');
    void context.syncService?.getSyncStatus();
    void context.mediaFilesService?.allResources();
    expect(invokeMethodAsync).toHaveBeenCalledTimes(1);
  });

  it.each(['crdt', 'fwdata'] as const)('has the drafts of its user back before anything of a %s project can be edited', async (type) => {
    let finish = () => {};
    bringBackDrafts.mockClear().mockImplementationOnce(() => new Promise<void>((resolve) => (finish = resolve)));
    mountOpenProject(type);
    const context = projectView.mock.results[0].value as ProjectContext;
    await vi.waitFor(() => expect(bringBackDrafts).toHaveBeenCalledExactlyOnceWith(`${type}:open-project`, 'user'));
    await new Promise(resolve => setTimeout(resolve, 20));
    expect(context.maybeApi).toBeUndefined();
    finish();
    await vi.waitFor(() => expect(context.maybeApi).toBeDefined());
  });

  it('leaves nothing unsaved behind once the open project is deleted in another window', async () => {
    projectView.mockImplementationOnce(() => {
      sessionStorage.setItem('draft-task:crdt:open-project:', '[["a", "typed before"]]');
      sessionStorage.setItem('draft-task:crdt:other-project:', '[["a", "typed"]]');
      // Like the page of a word that was deleted before: what was typed there is stored a moment after it closed
      watch.pre(() => 0, () => () => void tick().then(() => sessionStorage.setItem('unsaved-entry:crdt:open-project:a', '[{}]')));
      return useProjectContext();
    });
    mountOpenProject('crdt');

    notifyDeleted('open-project');
    await vi.waitFor(() => expect(document.body.textContent).toContain('Project not found'));
    await new Promise(resolve => setTimeout(resolve, 50));

    expect(Object.keys(sessionStorage)).toEqual(['draft-task:crdt:other-project:']);
  });

  it('keeps a FieldWorks Classic project open when a project with the same name is deleted', async () => {
    mountOpenProject('fwdata');
    notifyDeleted('open-project');
    await new Promise(resolve => setTimeout(resolve, 50));
    expect(document.body.textContent).not.toContain('Project not found');
  });

  it.each([['crdt', 'openCrdtProject'], ['fwdata', 'openFwDataProject']] as const)(
    'asks .NET to open a %s project before the project view renders, and for nothing else first', async (type, open) => {
      const calls: string[] = [];
      projectView.mockImplementationOnce(() => void calls.push('render'));
      setupServiceProvider();
      setupBrowserAppServices();
      window.lexbox.ServiceProvider.setService(DotnetService.ProjectServicesProvider, new Proxy({}, {
        get: (_, method: string) => () => {
          calls.push(method);
          return Promise.resolve(undefined);
        },
      }) as IProjectServicesProvider);

      view = mount(DotnetProjectView, {target: document.body, props: {code: 'project', type}});

      await vi.waitFor(() => expect(document.body.textContent).toContain('Project not found'));
      expect(calls).toEqual([open, 'render']);
    });
});
