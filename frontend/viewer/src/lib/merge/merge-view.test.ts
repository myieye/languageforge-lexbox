import {afterEach, beforeAll, beforeEach, describe, expect, it, vi} from 'vitest';
import {flushSync, mount, unmount} from 'svelte';
import {mergeDemoIds, mergeDemoWords} from './demo-words';
import type {IEntry} from '$lib/dotnet-types';

// jsdom lacks these layout APIs; stub them before the components load.
vi.stubGlobal('matchMedia', (query: string) => ({
  matches: false, media: query, onchange: null,
  addEventListener: () => {}, removeEventListener: () => {}, addListener: () => {}, removeListener: () => {}, dispatchEvent: () => false,
}));
vi.stubGlobal('ResizeObserver', class { observe() {} unobserve() {} disconnect() {} });
vi.stubGlobal('scrollTo', () => {});
Element.prototype.animate = () => ({cancel() {}, finish() {}, onfinish: null}) as unknown as Animation;
Element.prototype.scrollIntoView = () => {};
Element.prototype.scrollTo = () => {};
Element.prototype.hasPointerCapture = () => false;

// The router reads the URL when it is imported
window.history.replaceState({}, '', '/testing/project-view/dashboard');

describe('the merge page in the demo project', () => {
  let app: ReturnType<typeof mount> | undefined;
  beforeAll(() => import('../../App.svelte'), 120_000);
  beforeEach(async () => {
    (await import('$lib/services/service-provider')).setupServiceProvider();
    (await import('$lib/services/browser-app-services')).setupBrowserAppServices();
    (await import('$lib/services/event-bus')).useEventBus();
  });
  afterEach(async () => {
    // The word list looks at its scroll position once more after it was opened
    await new Promise(resolve => setTimeout(resolve, 600));
    if (app) await unmount(app);
    app = undefined;
    document.body.innerHTML = '';
  });

  const api = () => window.__PLAYWRIGHT_UTILS__.demoApi;
  const text = () => document.body.textContent?.replace(/\s+/g, ' ') ?? '';
  const button = (name: string | RegExp) => [...document.querySelectorAll('button')]
    .find(b => (typeof name === 'string' ? (b.ariaLabel ?? b.textContent)?.trim() === name : name.test((b.ariaLabel ?? b.textContent)?.trim() ?? '')));
  async function click(name: string | RegExp) {
    await vi.waitFor(() => expect(button(name), `${String(name)} in ${text().slice(0, 1500)}`).toBeTruthy());
    button(name)!.click();
    flushSync();
  }
  const summary = () => document.querySelector('[data-testid=merge-summary]')?.textContent;

  async function open(pair: readonly [string, string] | readonly string[], design = 'result') {
    const {navigate} = await import('svelte-routing');
    navigate('/testing/project-view/dashboard');
    const appComponent = (await import('../../App.svelte')).default;
    app = mount(appComponent, {target: document.body});
    await vi.waitFor(() => expect(window.__PLAYWRIGHT_UTILS__?.demoApi).toBeTruthy(), 10_000);
    const words = mergeDemoWords(await api().getPartsOfSpeech());
    for (const word of words) {
      if (await api().getEntry(word.id)) await api().updateEntry(word, word);
      else await api().createEntry(word, {includeComplexFormsAndComponents: false, autoAddMainPublication: false});
    }
    navigate(`/testing/project-view/merge?entryId=${pair[1]}&otherId=${pair[0]}&design=${design}`);
    await vi.waitFor(() => expect(summary()).toBeTruthy(), 10_000);
  }
  const senses = (entry: IEntry | undefined) => entry?.senses.map(sense => sense.gloss.en);

  it('merges a duplicate, combines the same meaning, and undoes it', async () => {
    const [stays, goes] = mergeDemoIds.duplicate;
    await open(mergeDemoIds.duplicate);
    expect(text()).toContain('kalumba₂ will be merged into kalumba₁.');
    expect(text()).toContain('Check the tone.; Recorded in the second workshop.');
    expect(summary()).toBe('3 meanings · everything is kept');
    await click('Combine');
    expect(summary()).toBe('2 meanings · everything is kept');
    await vi.waitFor(() => expect(document.activeElement?.tagName).toBe('H3'));

    await click('Merge words');
    await vi.waitFor(async () => expect(await api().getEntry(goes)).toBeUndefined(), 5000);
    const merged = await api().getEntry(stays);
    expect(senses(merged)).toEqual(['child; young one', 'beginner']);
    expect(merged?.senses[0].exampleSentences).toHaveLength(2);
    await vi.waitFor(() => expect(text()).toContain('Merged kalumba₂ into kalumba₁'));

    await click('Undo');
    await vi.waitFor(async () => expect(senses(await api().getEntry(goes))).toEqual(['Child; young one']), 5000);
    expect(senses(await api().getEntry(stays))).toEqual(['child', 'beginner']);
  }, 60_000);

  it('says what is lost, and offers a variant when the words differ', async () => {
    await open(mergeDemoIds.plural);
    expect(summary()).toBe("2 meanings · 1 value won't be kept");
    expect(text()).toContain("Won't be kept");
    await click('Make mitendo a variant');
    await vi.waitFor(async () => expect((await api().getEntry(mergeDemoIds.plural[1]))?.variantOf.map(v => v.mainEntryId)).toEqual([mergeDemoIds.plural[0]]), 5000);
  }, 60_000);

  it('combines by dropping a card on another one, and moves by dropping it on a column', async () => {
    const [stays, goes] = mergeDemoIds.homographs;
    await open(mergeDemoIds.homographs, 'cards');
    const card = (gloss: string) => document.querySelector(`article[aria-label="${gloss}"]`)!;
    const column = (name: string) => document.querySelector(`section[aria-label="${name}"]`)!;
    const drag = (from: Element, to: Element) => {
      // jsdom has no DragEvent
      const fire = (target: Element, type: string) => { target.dispatchEvent(new Event(type, {bubbles: true, cancelable: true})); flushSync(); };
      fire(from, 'dragstart');
      fire(to, 'dragover');
      fire(to, 'drop');
    };
    drag(card('plate'), column('mbalezo₂'));
    expect(button('Merge words')?.disabled).toBe(false);
    drag(card('plate'), column('mbalezo₁'));
    expect(button('Move meanings')?.disabled).toBe(true);
    drag(card('plate'), card('bowl'));
    expect(summary()).toBe('2 meanings · everything is kept');
    await click('Merge words');
    await vi.waitFor(async () => expect(senses(await api().getEntry(goes))).toEqual(['to spread out', 'bowl; plate']), 5000);
    expect(await api().getEntry(stays)).toBeUndefined();
  }, 60_000);

  it('changes nothing when the cards are cancelled', async () => {
    const [first, second] = mergeDemoIds.homographs;
    await open(mergeDemoIds.homographs, 'cards');
    // mbalezo₂ stays, since it has more meanings. "plate" may stay where it is, so nothing can be saved yet.
    expect(button('Move meanings')?.disabled).toBe(true);
    await click('Swap');
    await click('Move all');
    expect(text()).toContain('Will be merged into mbalezo₁');
    expect(button('Merge words')?.disabled).toBe(false);
    await click('Cancel');
    expect(senses(await api().getEntry(first))).toEqual(['plate']);
    expect(senses(await api().getEntry(second))).toEqual(['to spread out', 'bowl']);
  }, 60_000);
});
