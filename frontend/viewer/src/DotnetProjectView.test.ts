import {afterEach, describe, expect, it, vi} from 'vitest';
import {mount, unmount} from 'svelte';
import {DotnetService} from '$lib/dotnet-types';
import type {DotNet} from '@microsoft/dotnet-js-interop';
import type {IProjectServicesProvider} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IProjectServicesProvider';
import type {IProjectScope} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IProjectScope';
import {setupServiceProvider} from '$lib/services/service-provider';
import {setupBrowserAppServices} from '$lib/services/browser-app-services';
import {useProjectContext, type ProjectContext} from '$project/project-context.svelte';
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
  });

  it.each(['crdt', 'fwdata'] as const)('shows "Project not found" for a %s project that no longer exists', async (type) => {
    setupServiceProvider();
    setupBrowserAppServices();
    window.lexbox.ServiceProvider.setService(DotnetService.ProjectServicesProvider, {
      tryGetCrdtProjectName: () => Promise.resolve(undefined),
      openCrdtProject: () => Promise.resolve(undefined),
      openFwDataProject: () => Promise.resolve(undefined),
    } as Partial<IProjectServicesProvider> as IProjectServicesProvider);

    view = mount(DotnetProjectView, {target: document.body, props: {code: 'deleted-project', type}});

    await vi.waitFor(() => expect(document.body.textContent).toContain('Project not found'));
    expect(document.body.querySelector('button')?.textContent).toContain('Go to home page');
  });

  it.each(['crdt', 'fwdata'] as const)('has the drafts of its user back before anything of a %s project can be edited', async (type) => {
    let finish = () => {};
    bringBackDrafts.mockClear().mockImplementationOnce(() => new Promise<void>((resolve) => (finish = resolve)));
    // A class instance like the real one, since $state would wrap a plain object in its own proxy
    const service = new (class { invokeMethodAsync = vi.fn(() => Promise.resolve('result')); })() as unknown as DotNet.DotNetObject;
    const scope = {projectName: 'Open project', miniLcm: service, projectData: {lastUserId: 'user'}} as IProjectScope;
    setupServiceProvider();
    setupBrowserAppServices();
    window.lexbox.ServiceProvider.setService(DotnetService.ProjectServicesProvider, {
      tryGetCrdtProjectName: () => Promise.resolve(undefined),
      openCrdtProject: () => Promise.resolve(scope),
      openFwDataProject: () => Promise.resolve(scope),
    } as Partial<IProjectServicesProvider> as IProjectServicesProvider);
    projectView.mockClear();
    view = mount(DotnetProjectView, {target: document.body, props: {code: 'open-project', type}});

    const context = projectView.mock.results[0].value as ProjectContext;
    await vi.waitFor(() => expect(bringBackDrafts).toHaveBeenCalledExactlyOnceWith(`${type}:open-project`, 'user'));
    await new Promise(resolve => setTimeout(resolve, 20));
    expect(context.maybeApi).toBeUndefined();
    finish();
    await vi.waitFor(() => expect(context.maybeApi).toBeDefined());
  });
});
