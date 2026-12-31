import {expect, test} from '@playwright/test';
import type {ICreateEntryOptions} from '$lib/dotnet-types';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import {DemoProjectPage} from './demo-project.page';

// The orders in which typing, a merge of the word (D), the undoing of that (R) elsewhere and the end can meet, with slow answers
const ends = ['leave the field', 'open another word', 'go to another page', 'reload', 'lose the connection and reload', 'lose the connection for a moment'] as const;
const slow = ['nothing', 'where it was merged', 'the word', 'the deleted word'] as const;
for (const events of ['D', 'DR', 'DRD', 'sD', 'sDR']) for (const what of slow) for (const pause of [0, 400]) for (const end of ends) {
  test(`merged: typed, ${events}, ${pause} ms apart, ${what} is slow, ${end}`, async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
    await projectPage.selectEntryByFilter(headword);
    await projectPage.entriesList.searchInput.fill('');
    await page.waitForTimeout(500);
    const gloss = page.locator('[data-field-id="gloss"] input').first();
    await gloss.click();
    await page.keyboard.press('End');
    await page.evaluate(({id, what, other}) => {
      const {demoApi: api, setHistoryService} = window.__PLAYWRIGHT_UTILS__;
      const w = window as unknown as {said: string, copy?: unknown, slow: number, del: () => Promise<void>, restore: () => Promise<void>};
      w.said = ''; w.slow = 0;
      new MutationObserver(() => document.querySelectorAll('[data-sonner-toast]').forEach(t => { if (!w.said.includes(t.textContent!)) w.said += t.textContent + '\n'; }))
        .observe(document.body, {subtree: true, childList: true, characterData: true});
      const wait = (is: string) => is === what && w.slow ? new Promise(r => setTimeout(r, w.slow)) : undefined;
      let deleted = false;
      const [getEntry, updateEntry, getMergedInto] = [api.getEntry.bind(api), api.updateEntry.bind(api), api.getMergedInto.bind(api)];
      api.getEntry = async (e) => { const found = deleted && e === id ? undefined! : await getEntry(e); await wait('the word'); return found; };
      api.updateEntry = async (b, a) => { await new Promise(r => setTimeout(r, 100)); if (deleted && a.id === id) throw new Error('Not found'); return updateEntry(b, a); };
      api.getMergedInto = async (e) => { const into = deleted && e === id ? other : await getMergedInto(e); await wait('where it was merged'); return into; };
      setHistoryService({getDeletedEntry: async () => { const found = undefined; await wait('the deleted word'); return found; }} as unknown as IHistoryServiceJsInvokable);
      w.del = async () => { deleted = true; w.copy = structuredClone(await getEntry(id)); // the demo takes a while, and the save must not come between
        await api.deleteEntry(id); };
      w.restore = async () => { deleted = false; await api.createEntry(structuredClone(w.copy) as never, {} as ICreateEntryOptions); w.copy = undefined; };
    }, {id: entryId, what, other: await projectPage.api.getEntryAtIndex(30).then((e) => e.entryId)});
    await page.keyboard.type(' z6z');
    if (events.startsWith('s')) await page.keyboard.press('Tab');
    await page.evaluate(async ({events, pause}) => {
      const w = window as unknown as {slow: number, del: () => Promise<void>, restore: () => Promise<void>};
      w.slow = 1500;
      for (const e of events.replace('s', '')) { await (e === 'D' ? w.del() : w.restore()); if (pause) await new Promise(r => setTimeout(r, pause)); }
    }, {events, pause});
    if (end === 'leave the field') await page.evaluate(() => (document.activeElement as HTMLElement)?.blur());
    else if (end === 'open another word') await projectPage.entriesList.entryRows.filter({hasNotText: headword}).first().evaluate((e: HTMLElement) => e.click())
;    else if (end === 'go to another page') await page.getByRole('button', {name: 'Dashboard'}).first().evaluate((e: HTMLElement) => e.click());
    else if (end === 'lose the connection for a moment') {
      await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-lost')));
      await page.waitForTimeout(200);
      await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-restored')));
    } else {
      if (end !== 'reload') await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-lost')));
      const kept = await page.evaluate(async () => {
        window.dispatchEvent(new Event('beforeunload'));
        await new Promise(r => setTimeout(r, 200));
        // Blazor's calls fail from now on
        window.__PLAYWRIGHT_UTILS__.demoApi.updateEntry = () => Promise.reject(new Error('Cannot send data'));
        window.dispatchEvent(new Event('pagehide'));
        await new Promise(r => setTimeout(r, 50));
        return JSON.stringify({...sessionStorage}) + (window as unknown as {said: string}).said + JSON.stringify((window as unknown as {copy: unknown}).copy ?? '');
      });
      // The note about the merge quotes the text, but goes with the page
      expect(kept + JSON.stringify(await projectPage.api.getEntry(entryId) ?? '')).toContain('z6z');
      return;
    }
    await expect(async () => {
      const found = await page.evaluate(async (id) => {
        const w = window as unknown as {said: string, copy?: unknown};
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        return {said: w.said + (document.querySelector('[data-testid=merged-entry-alert]')?.textContent ?? ''), stored: JSON.stringify(await api.getEntry(id) ?? ''), copy: JSON.stringify(w.copy ?? '')};
      }, entryId);
      expect(Object.entries(found).filter(([, v]) => v.includes('z6z')).map(([k]) => k), found.said).not.toEqual([]);
    }).toPass({timeout: 5000});
  });
}
