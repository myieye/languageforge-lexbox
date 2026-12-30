import {afterEach, describe, expect, it, vi} from 'vitest';
import {mount, unmount} from 'svelte';
import {DotnetService} from '$lib/dotnet-types';
import type {IProjectServicesProvider} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IProjectServicesProvider';
import {setupServiceProvider} from '$lib/services/service-provider';
import {setupBrowserAppServices} from '$lib/services/browser-app-services';
import DotnetProjectView from './DotnetProjectView.svelte';

// The real project view needs a whole project; only what DotnetProjectView renders around it matters here.
const projectView = vi.hoisted(() => vi.fn());
vi.mock('./ProjectView.svelte', () => ({default: projectView}));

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
      openCrdtProject: () => Promise.resolve(undefined),
      openFwDataProject: () => Promise.resolve(undefined),
    } as Partial<IProjectServicesProvider> as IProjectServicesProvider);

    view = mount(DotnetProjectView, {target: document.body, props: {code: 'deleted-project', type}});

    await vi.waitFor(() => expect(document.body.textContent).toContain('Project not found'));
    expect(document.body.querySelector('button')?.textContent).toContain('Go to home page');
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
