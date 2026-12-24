import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import {flushSync, mount, unmount} from 'svelte';
import {DotnetService, type IServerStatus} from '$lib/dotnet-types';

vi.stubGlobal('matchMedia', (query: string) => ({
  matches: false, media: query, onchange: null,
  addEventListener: () => {}, removeEventListener: () => {}, addListener: () => {}, removeListener: () => {}, dispatchEvent: () => false,
}));
vi.stubGlobal('ResizeObserver', class { observe() {} unobserve() {} disconnect() {} });
Element.prototype.animate = () => ({cancel() {}, finish() {}, onfinish: null}) as unknown as Animation;

describe('Create Example Project', () => {
  let app: ReturnType<typeof mount> | undefined;
  beforeEach(async () => {
    (await import('$lib/services/service-provider')).setupServiceProvider();
    (await import('$lib/services/browser-app-services')).setupBrowserAppServices();
    const {mockFwLiteConfig, mockUpdateService} = await import('$project/demo/in-memory-demo-api');
    window.lexbox.ServiceProvider.setService(DotnetService.FwLiteConfig, mockFwLiteConfig);
    window.lexbox.ServiceProvider.setService(DotnetService.UpdateService, mockUpdateService);
    await (await import('$lib/author/local-author-name.svelte')).useLocalAuthorName().set('');
  });
  afterEach(async () => {
    if (app) await unmount(app);
    app = undefined;
    // bits-ui restores the body style 24ms after a dialog unmounts
    await new Promise(resolve => setTimeout(resolve, 50));
    document.body.innerHTML = '';
  });

  async function clickCreate(account: IServerStatus | undefined) {
    const homeViewStory = (await import('../stories/home/HomeViewStory.svelte')).default;
    app = mount(homeViewStory, {target: document.body, props: {loggedIn: false, localProjects: []}});
    const service = window.lexbox.ServiceProvider.getService(DotnetService.CombinedProjectsService);
    service.knownLexboxAccount = () => Promise.resolve(account);
    const createDemoProject = vi.spyOn(service, 'createDemoProject');
    const button = await vi.waitFor(() => {
      const button = [...document.querySelectorAll('button')].find(b => b.textContent?.includes('Create Example Project'));
      expect(button).toBeTruthy();
      return button!;
    });
    button.click();
    flushSync();
    return createDemoProject;
  }

  it('asks for a name when no Lexbox account is known', async () => {
    const createDemoProject = await clickCreate(undefined);
    await vi.waitFor(() => expect(document.querySelector('#author-name')).toBeTruthy());
    expect(createDemoProject).not.toHaveBeenCalled();
  }, 60_000);

  it('asks for no name when a Lexbox account is known', async () => {
    const createDemoProject = await clickCreate({displayName: 'Lexbox', loggedIn: false, loggedInAs: 'Pat Example', server: {id: 'lexbox', displayName: 'Lexbox', authority: 'https://lexbox.org'}});
    await vi.waitFor(() => expect(createDemoProject).toHaveBeenCalled());
    expect(document.querySelector('#author-name')).toBeNull();
  }, 60_000);
});
