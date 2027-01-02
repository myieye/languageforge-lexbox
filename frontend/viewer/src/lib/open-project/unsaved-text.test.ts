import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
import {flushSync, mount, unmount} from 'svelte';
import {afterEach, beforeAll, beforeEach, expect, test, vi} from 'vitest';
import type CommentsHost from './test/CommentsHost.svelte';
import {hasUnsavedText} from './unsaved-text';

vi.stubGlobal('matchMedia', (query: string) => ({
  matches: false, media: query, onchange: null,
  addEventListener: () => {}, removeEventListener: () => {}, addListener: () => {}, removeListener: () => {}, dispatchEvent: () => false,
}));
vi.stubGlobal('ResizeObserver', class { observe() {} unobserve() {} disconnect() {} });
Element.prototype.animate = () => ({cancel() {}, finish() {}, onfinish: null}) as unknown as Animation;

const comment: IUserComment = {
  id: 'c', commentThreadId: 't', text: 'as it was', createdAt: '2026-01-01T00:00:00Z', updatedAt: '2026-01-01T00:00:00Z',
};
let host: typeof CommentsHost;
let app: ReturnType<typeof mount>;

beforeAll(async () => {
  (await import('$lib/services/service-provider')).setupServiceProvider();
  (await import('$lib/services/browser-app-services')).setupBrowserAppServices();
  // Imported after the stubs above: some components read matchMedia when their module loads
  host = (await import('./test/CommentsHost.svelte')).default;
}, 60_000);

beforeEach(() => {
  app = mount(host, {target: document.body, props: {comment}});
  flushSync();
});

afterEach(async () => {
  await unmount(app);
  document.body.innerHTML = '';
});

function type(field: string, text: string) {
  const textarea = document.querySelector<HTMLTextAreaElement>(field)!;
  textarea.value = text;
  textarea.dispatchEvent(new Event('input', {bubbles: true}));
  flushSync();
}

test.each([
  ['a new conversation', '[placeholder="Start a conversation..."]', ''],
  ['a reply', '[placeholder="Reply..."]', ''],
  ['an edited comment', '[aria-label="Edit comment"]', 'as it was'],
])('%s counts until it is empty or as it was', (_, field, unchanged) => {
  expect(hasUnsavedText()).toBe(false);
  type(field, 'half a comm');
  expect(hasUnsavedText()).toBe(true);
  type(field, unchanged);
  expect(hasUnsavedText()).toBe(false);
});

test('text on a page that was left no longer counts', async () => {
  type('[placeholder="Reply..."]', 'half a comm');
  await unmount(app);
  expect(hasUnsavedText()).toBe(false);
  app = mount(host, {target: document.body, props: {comment}});
});
