import {afterEach, describe, expect, it, vi} from 'vitest';
import {mount, unmount} from 'svelte';
import {DotnetService, ProjectDataFormat} from '$lib/dotnet-types';
import type {IProjectEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IProjectEvent';
import {FwEventType} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/FwEventType';
import {useEventBus} from '$lib/services/event-bus';
import type {IProjectServicesProvider} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IProjectServicesProvider';
import type {DotNet} from '@microsoft/dotnet-js-interop';
import {wrapInProxy} from '$lib/services/service-provider-dotnet';
import {setupServiceProvider} from '$lib/services/service-provider';
import {setupBrowserAppServices} from '$lib/services/browser-app-services';
import DotnetProjectView from './DotnetProjectView.svelte';

// The real project view needs a whole project; only what DotnetProjectView renders around it matters here.
vi.mock('./ProjectView.svelte', () => ({default: () => {}}));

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

  it('sends nothing more to a project that was deleted', async () => {
    let gone = false;
    const invokeMethodAsync = vi.fn(() => Promise.resolve('entry'));
    const api = wrapInProxy({invokeMethodAsync} as unknown as DotNet.DotNetObject, DotnetService.MiniLcmApi, () => gone);
    await expect(api.getEntry('id')).resolves.toBe('entry');

    gone = true;
    void api.getEntry('id');

    expect(invokeMethodAsync).toHaveBeenCalledTimes(1);
  });

  it('shows "Project not found" once the open project is deleted in another window', async () => {
    setupServiceProvider();
    setupBrowserAppServices();
    window.lexbox.ServiceProvider.setService(DotnetService.ProjectServicesProvider, {
      tryGetCrdtProjectName: () => Promise.resolve('Open project'),
      openCrdtProject: () => new Promise(() => {}),
    } as Partial<IProjectServicesProvider> as IProjectServicesProvider);
    view = mount(DotnetProjectView, {target: document.body, props: {code: 'open-project', type: 'crdt'}});
    function deleted(name: string) {
      useEventBus().notifyEvent({
        type: FwEventType.ProjectEvent,
        isGlobal: true,
        project: {name, dataFormat: ProjectDataFormat.Harmony},
        event: {type: FwEventType.ProjectDeleted, isGlobal: false},
      } as IProjectEvent);
    }

    deleted('other-project');
    await new Promise(resolve => setTimeout(resolve, 50));
    expect(document.body.textContent).not.toContain('Project not found');

    deleted('open-project');
    await vi.waitFor(() => expect(document.body.textContent).toContain('Project not found'));
  });
});
