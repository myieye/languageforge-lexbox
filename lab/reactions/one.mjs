import {ready, browser, open, svc, api, numbers, shot, step, A, B, FOLDER} from './lite.mjs';
import {randomUUID} from 'crypto';
import {existsSync} from 'fs';
const [,, kind = 'crdt', code = 'demo'] = process.argv;
const base = kind === 'crdt' ? `${A}/project/${code}` : `${A}/fwdata/${code}`;
const home = await open(A, 'home');
if (kind === 'crdt' && !(await svc(home, 'CombinedProjectsService', 'localProjects')).some(p => p.code === code)) await svc(home, 'CombinedProjectsService', 'createDemoProject', code);
const w1 = await open(`${base}/browse`, 'w1'), w2 = await open(`${base}/browse`, 'w2');
for (const w of [w1, w2]) await ready(w, code, kind);
const ws = (await api(w1, 'getWritingSystems')).vernacular[0].wsId;
step('vernacular', ws, 'features', JSON.stringify(await api(w1, 'supportedFeatures')));
const word = (h, glosses, note) => { const id = randomUUID(); return {id, lexemeForm: {[ws]: h}, citationForm: {}, literalMeaning: {}, note: note ? {en: {spans: [{text: note, ws: 'en'}]}} : {}, morphType: 'Stem', homographNumber: 0,
  components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [],
  senses: glosses.map((g, i) => ({id: randomUUID(), entryId: id, order: i + 1, gloss: {en: g}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []}))}; };
const H = 'zz' + Math.random().toString(36).slice(2, 6).replace(/\d/g, 'k');
const words = [word(H, ['tree', 'wood'], 'tall'), word(H, ['tree'], 'green'), word(H, ['river'])];
for (const w of words) await api(w1, 'createEntry', w, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
const ids = Object.fromEntries(words.map((w, i) => [String.fromCharCode(97 + i), w.id]));
step('created', H, await numbers(w1, ids));
const openWord = (w, id) => w.goto(`${base}/browse?entryId=${id}&entryOpen=true`);
const menu = w => w.locator('header button').filter({has: w.locator('.i-mdi-dots-vertical')});
const merge = async (w, id, hint, combine) => {
  await openWord(w, id);
  await w.waitForTimeout(800);
  await menu(w).click();
  await w.getByRole('menuitem', {name: 'Merge with...'}).click();
  await w.getByTestId('merge-candidate').filter({hasText: hint}).first().click();
  await w.getByRole('heading', {name: 'Merge words'}).waitFor();
  if (combine) await w.getByRole('button', {name: 'Combine'}).first().click();
  await shot(w, `${kind}-merge-page`);
  console.log('   page:', (await w.getByText('will be merged into').first().textContent()).trim());
  await w.getByRole('button', {name: 'Merge words'}).last().click();
  await w.getByText(/^Merged .* into/).first().waitFor();
  console.log('   toast:', (await w.getByText(/^Merged .* into/).first().textContent()).trim());
};
await openWord(w2, ids.b); await w2.waitForTimeout(1500);
// something typed in the second window, not left yet
const note = w2.locator('[data-field-id="note"] [contenteditable="true"]').first(); await note.click(); await w2.keyboard.press('End'); await w2.keyboard.type(' leaves');
await merge(w1, ids.b, 'wood', true);
step('merged b into a', await numbers(w1, ids));
await w2.getByTestId('merged-entry-alert').waitFor(); await w2.waitForTimeout(500);
step('w2 says:', (await w2.getByTestId('merged-entry-alert').innerText()).replace(/\n/g, ' / ')); await shot(w2, `${kind}-merged-elsewhere`);
if (kind === 'crdt') {
  await w2.getByRole('button', {name: 'Undo merge'}).click(); await w2.getByTestId('merged-entry-alert').waitFor({state: 'hidden'}); await w2.waitForTimeout(1500);
  step('undone in w2, typed text back?', await numbers(w1, ids));
  await merge(w1, ids.b, 'wood', true); step('merged again', await numbers(w1, ids));
  await w1.goto(`${base}/activity`); await w1.getByRole('row').first().waitFor(); await w1.waitForTimeout(1500);
  const rows = async () => (await w1.getByRole('row').allInnerTexts()).slice(0, 5).map(r => r.replace(/\s+/g, ' ').trim());
  step('activity', JSON.stringify(await rows())); await shot(w1, 'activity-merge');
  step('detail', (await w1.locator('.change-list').innerText()).replace(/\s+/g, ' ').slice(0, 600));
  await w1.getByRole('button', {name: 'Undo merge'}).click(); await w1.getByText('The merge was undone').waitFor(); await w1.waitForTimeout(1200);
  step('undone in activity', await numbers(w1, ids)); step('activity', JSON.stringify((await rows()).slice(0, 3)));
  await w1.getByRole('row').first().click(); await w1.waitForTimeout(1500); await shot(w1, 'activity-undo');
  step('detail', (await w1.locator('.change-list').innerText()).replace(/\s+/g, ' ').slice(0, 700));
  await merge(w1, ids.b, 'wood', true); step('merged a third time', await numbers(w1, ids));
  await openWord(w1, ids.a); await w1.waitForTimeout(1500);
  await menu(w1).click(); await w1.getByRole('menuitem', {name: 'History'}).click(); await w1.waitForTimeout(2000);
  step('history of a', JSON.stringify((await w1.getByRole('dialog').getByRole('row').allInnerTexts()).map(r => r.split('\n')[0]))); await shot(w1, 'history');
  await w1.getByRole('dialog').getByRole('button', {name: 'Undo merge'}).click(); await w1.waitForTimeout(2000);
  step('undone in history', await numbers(w1, ids)); await w1.keyboard.press('Escape');
}
// likely duplicates
await w1.goto(`${base}/duplicates`); await w1.waitForTimeout(3500); await shot(w1, `${kind}-duplicates`);
step('duplicates', (await w1.locator('main, body').first().innerText()).replace(/\s+/g, ' ').slice(0, 500));
// add a meaning from the warning
await w1.goto(`${base}/browse`); await w1.waitForTimeout(1500);
await w1.getByRole('button', {name: /New Word|New Entry/}).first().click();
const dlg = w1.getByRole('dialog'); await dlg.locator('[data-field-id="lexemeForm"] input').first().fill(H); await dlg.locator('[data-field-id="gloss"] input').first().fill('forest'); await w1.waitForTimeout(2000);
await shot(w1, `${kind}-add-meaning`);
await w1.getByRole('button', {name: /^This word may already exist/}).first().click(); await w1.waitForTimeout(800); await shot(w1, `${kind}-add-meaning`);
await dlg.getByRole('button', {name: 'Add as new meaning'}).first().click(); await w1.waitForTimeout(2000);
step('after adding a meaning', await numbers(w1, ids));
await w1.getByRole('button', {name: 'Undo', exact: true}).last().click(); await w1.waitForTimeout(1500); step('undone', await numbers(w1, ids));
await browser.close();
