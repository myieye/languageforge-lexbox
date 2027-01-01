import {afterEach, beforeAll, beforeEach, expect, it, vi} from 'vitest';
import {mount, unmount} from 'svelte';

vi.stubGlobal('matchMedia', (query: string) => ({
  matches: false, media: query, onchange: null,
  addEventListener: () => {}, removeEventListener: () => {}, addListener: () => {}, removeListener: () => {}, dispatchEvent: () => false,
}));

let app: ReturnType<typeof mount> | undefined;
// Imported after the stub above; slow the first time
beforeAll(() => import('./test/NewEntryDialogHost.svelte'), 120_000);
beforeEach(async () => {
  (await import('$lib/services/service-provider')).setupServiceProvider();
  (await import('$lib/services/browser-app-services')).setupBrowserAppServices();
  (await import('$lib/services/event-bus')).useEventBus();
});
afterEach(async () => {
  if (app) await unmount(app);
  app = undefined;
  document.body.innerHTML = '';
});

it('can be put on the page when the writing systems of the project are loaded already', async () => {
  const host = (await import('./test/NewEntryDialogHost.svelte')).default;
  app = mount(host, {target: document.body});
  await vi.waitFor(() => expect(document.body.textContent).toContain('mounted'), 4000);
});
