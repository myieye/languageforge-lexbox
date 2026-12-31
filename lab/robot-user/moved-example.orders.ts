import {expect, test, type Page} from '@playwright/test';
import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

// The orders in which moving an example, saving that, an update from elsewhere and a refusal can meet (seed 84028).
// Copy to frontend/viewer/tests/ui, as moved-example.orders.test.ts, to run.
type Change = 'none' | 'a note' | 'examples turned around' | 'the other example deleted' | 'this example deleted' | 'another example in front' | 'meanings turned around' | 'the meaning deleted';
const changes: Change[] = ['none', 'a note', 'examples turned around', 'the other example deleted', 'this example deleted', 'another example in front', 'meanings turned around', 'the meaning deleted'];
const moments = ['while the menu is open', 'loading before the move, shown after it', 'while the move is being saved', 'after it was saved'] as const;

type Test = {
  said: string, refuse: boolean, holdLoads: boolean, holdSaves: boolean, release: (() => void)[],
  change: (what: Change) => Promise<void>, stored: () => IEntry | undefined,
};

async function open(page: Page): Promise<void> {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const id = await projectPage.api.getEntryIdAtIndex(1);
  await page.evaluate(async (id) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const entry = (await api.getEntry(id))!;
    const example = (senseId: string, text: string) => ({id: crypto.randomUUID(), senseId, sentence: {seh: {spans: [{text, ws: 'seh'}]}}, translations: []});
    const senses = ['one', 'two'].map((text) => {
      const senseId = crypto.randomUUID();
      return {id: senseId, entryId: id, gloss: {en: text}, definition: {}, semanticDomains: [], pictures: [], exampleSentences: [example(senseId, text + ' A'), example(senseId, text + ' B')]};
    });
    await api.updateEntry(entry, {...entry, senses} as unknown as IEntry);
    const [getEntry, updateEntry] = [api.getEntry.bind(api), api.updateEntry.bind(api)];
    const find = () => (api as unknown as {_entries: IEntry[]})._entries.find((e) => e.id === id);
    const w: Test = {
      said: '', refuse: false, holdLoads: false, holdSaves: false, release: [], stored: find,
      change: async (what) => {
        const before = structuredClone(find()!), after = structuredClone(before), sense = after.senses.find((s) => s.gloss.en === 'one')!;
        if (what === 'none') return;
        if (what === 'a note') after.note = {en: {spans: [{text: 'theirs', ws: 'en'}]}};
        if (what === 'examples turned around') sense.exampleSentences.reverse();
        if (what === 'the other example deleted') sense.exampleSentences = sense.exampleSentences.filter((e) => e.sentence.seh.spans[0].text !== 'one B');
        if (what === 'this example deleted') sense.exampleSentences = sense.exampleSentences.filter((e) => e.sentence.seh.spans[0].text !== 'one A');
        if (what === 'another example in front') sense.exampleSentences.unshift({id: crypto.randomUUID(), senseId: sense.id, sentence: {seh: {spans: [{text: 'theirs', ws: 'seh'}]}}, translations: []});
        if (what === 'meanings turned around') after.senses.reverse();
        if (what === 'the meaning deleted') after.senses = after.senses.filter((s) => s !== sense);
        await updateEntry(before, after);
      },
    };
    (window as unknown as {t: Test}).t = w;
    new MutationObserver(() => document.querySelectorAll('[data-sonner-toast]').forEach((t) => { if (!w.said.includes(t.textContent)) w.said += t.textContent + '\n'; }))
      .observe(document.body, {subtree: true, childList: true, characterData: true});
    const held = () => new Promise<void>((resolve) => w.release.push(resolve));
    api.getEntry = async (e) => { const found = structuredClone(await getEntry(e)); if (w.holdLoads && e === id) await held(); return found; };
    // like the backend, and unlike the demo: only what differs is changed, on what is stored when it arrives
    api.updateEntry = async (before, after) => {
      if (w.holdSaves) await held();
      if (w.refuse) throw new Error('Refused');
      const now = structuredClone(find()!);
      const from = before.senses.find((s) => s.gloss.en === 'one')!, to = after.senses.find((s) => s.gloss.en === 'one'), sense = now.senses.find((s) => s.gloss.en === 'one');
      const order = (s: typeof from) => s.exampleSentences.map((e) => e.id).join();
      if (to && sense && order(from) !== order(to)) {
        const ids = to.exampleSentences.map((e) => e.id), known = sense.exampleSentences.filter((e) => ids.includes(e.id)).sort((a, b) => ids.indexOf(a.id) - ids.indexOf(b.id));
        sense.exampleSentences = sense.exampleSentences.map((e) => ids.includes(e.id) ? known.shift()! : e);
      }
      return updateEntry(find()!, now);
    };
  }, id);
  await projectPage.entriesList.selectEntryByIndex(1);
  await projectPage.entryView.waitForEntryLoaded();
  await expect.poll(() => shown(page)).toEqual(both);
}

const inPage = <R>(page: Page, run: (t: Test) => R) => page.evaluate(`(${run.toString()})(window.t)`) as Promise<Awaited<R>>;
const both = ['one A', 'one B'];
/** The two examples in their order, as they are stored and as they are on the screen. */
const stored = (page: Page) => inPage(page, (t) => t.stored()?.senses.find((s) => s.gloss.en === 'one')?.exampleSentences.map((e) => e.sentence.seh.spans[0].text).filter((x) => x.startsWith('one')) ?? []);
const shown = (page: Page) => page.locator('[data-field-id="sentence"]').evaluateAll((all) => all.flatMap((e) => e.textContent.match(/one [AB]/g) ?? []));

for (const change of changes) for (const moment of moments) for (const refuse of [false, true]) {
  test(`${change}, ${moment}${refuse ? ', and the move is refused' : ''}`, async ({page}) => {
    const pageErrors: string[] = [];
    page.on('pageerror', (e) => { if (!/ResizeObserver|Refused/.test(e.message)) pageErrors.push(e.message); });
    await open(page);
    const elsewhere = () => page.evaluate((change) => (window as unknown as {t: Test}).t.change(change), change);

    if (moment.startsWith('loading')) {
      await inPage(page, (t) => { t.holdLoads = true; });
      await elsewhere();
      await page.waitForTimeout(500);
      expect(await shown(page)).toEqual(both);
    }
    await page.getByTitle(/^Move Example 1, (Meaning|Sense) 1$/).click();
    const choices = page.getByRole('menuitem');
    await expect(choices).toHaveCount(2);
    if (moment === 'while the menu is open') { await elsewhere(); await page.waitForTimeout(700); }
    await page.evaluate((refuse) => { const {t} = window as unknown as {t: Test}; t.holdSaves = true; t.refuse = refuse; }, refuse);
    const before = await shown(page), n = await choices.count();
    // The menu goes with the example it belongs to, or when nothing is left to move
    if (!n) return void expect(await stored(page), 'the menu closed').toEqual(await shown(page));
    // Two people can turn them around at the same time; then the menu offers the first place
    const first = change === 'examples turned around' && moment === 'while the menu is open';
    // The menu goes out of sight with its meaning, but still works
    if (change === 'meanings turned around' && moment === 'while the menu is open') { await page.keyboard.press('End'); await page.keyboard.press('Enter'); }
    else await (first ? choices.first() : choices.last()).click();
    const wanted = before.length < 2 ? before : [...before].reverse();
    await expect.poll(() => shown(page), 'moved at once').toEqual(wanted);

    if (moment.startsWith('loading')) { await inPage(page, (t) => { t.release.splice(0, 1).forEach((r) => r()); }); await page.waitForTimeout(500); }
    if (moment === 'while the move is being saved') { await elsewhere(); await page.waitForTimeout(700); }
    expect(await shown(page), 'on the screen while it is being saved').toEqual(wanted);
    await inPage(page, (t) => { t.holdSaves = false; t.holdLoads = false; t.release.splice(0).forEach((r) => r()); });
    await page.waitForTimeout(1000);
    if (moment === 'after it was saved') { await elsewhere(); await page.waitForTimeout(700); }

    const [now, screen, said] = [await stored(page), await shown(page), await inPage(page, (t) => t.said)];
    expect(pageErrors).toEqual([]);
    expect(screen, 'the screen shows what is stored').toEqual(now);
    if (refuse) expect(said).toContain('not saved');
    else if (now.length === 2) expect(now).toEqual(change === 'examples turned around' && moment === 'after it was saved' ? both : wanted);
  });
}
