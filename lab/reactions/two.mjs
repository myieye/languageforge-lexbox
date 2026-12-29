// Two devices over a sync folder: a merge that turns into nothing, and a delete by one who didn't know a merge
import {ready as r, call, browser, open, svc, api, numbers, shot, step, A, B, FOLDER} from './lite.mjs';
import {randomUUID} from 'crypto';
const code = 'two-' + Math.random().toString(36).slice(2, 5);
const ha = await open(A, 'ha'), hb = await open(B, 'hb');
await svc(ha, 'CombinedProjectsService', 'createDemoProject', code);
const a = await open(`${A}/project/${code}/browse`, 'a');
const ready = w => r(w, code);
await ready(a);
const sync = async w => { const r = await call(w, 'syncService', 'syncWithFolder', FOLDER); console.log('   sync', JSON.stringify(r).slice(0, 160)); };
const ws = (await api(a, 'getWritingSystems')).vernacular[0].wsId;
const word = (h, glosses) => { const id = randomUUID(); return {id, lexemeForm: {[ws]: h}, citationForm: {}, literalMeaning: {}, note: {}, morphType: 'Stem', homographNumber: 0,
  components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [],
  senses: glosses.map((g, i) => ({id: randomUUID(), entryId: id, order: i + 1, gloss: {en: g}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []}))}; };
const [t, s, o, d, e] = [word('twotree', ['tree']), word('twotree', ['wood']), word('twotri', ['bush']), word('twodel', ['stays']), word('twodel', ['goes'])];
for (const x of [t, s, o, d, e]) await api(a, 'createEntry', x, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
const ids = {target: t.id, source: s.id, other: o.id, del: d.id, gone: e.id};
await sync(a);
console.log('   open', JSON.stringify(await svc(hb, 'CombinedProjectsService', 'openFromFolder', `${FOLDER}/${code}`)).slice(0, 200));
const b = await open(`${B}/project/${code}/browse`, 'b'); await ready(b);
step('b has', await numbers(b, ids));
const mergeNow = async (w, from, into) => { const [x, y] = [await api(w, 'getEntry', from), await api(w, 'getEntry', into)]; await api(w, 'mergeEntries', x, y, y, {}); };
// b first: other into source. a doesn't know that and merges source into target; then b deletes del, and a had merged gone into it
await mergeNow(b, o.id, s.id); if (process.argv[2] !== 'later') await api(b, 'deleteEntry', d.id);
await a.goto(`${A}/project/${code}/browse?entryId=${t.id}&entryOpen=true`); await ready(a);
await mergeNow(a, s.id, t.id); await mergeNow(a, e.id, d.id);
step('a before', await numbers(a, ids)); await a.waitForTimeout(1500);
const list = async w => (await w.getByRole('row').allInnerTexts()).filter(r => /two/.test(r)).map(r => r.replace(/\s+/g, ' ').trim());
await a.getByRole('textbox', {name: /search|filter/i}).first().fill('two'); await a.waitForTimeout(1500);
step('list a before', JSON.stringify(await list(a)));
if (process.argv[2] === 'later') await api(b, 'deleteEntry', d.id);
await sync(b); await sync(a); await a.waitForTimeout(2500);
step('a after', await numbers(a, ids)); step('list a after, without a reload', JSON.stringify(await list(a)));
step('open word of a shows', (await a.locator('[data-field-id="gloss"] input').evaluateAll(x => x.map(i => i.value))).join('|'));
await sync(b); step('b after', await numbers(b, ids));
await shot(a, 'two-list');
for (const [w, url, n] of [[a, A, 'a'], [b, B, 'b']]) {
  await w.goto(`${url}/project/${code}/activity`); await w.getByRole('row').first().waitFor(); await w.waitForTimeout(1500);
  step(`activity ${n}`, JSON.stringify((await w.getByRole('row').allInnerTexts()).slice(0, 5).map(r => r.replace(/\s+/g, ' ').trim())));
  for (const [text, name] of [['no effect', 'nothing'], ['Deleted', 'delete']]) {
    const row = w.getByRole('row').filter({hasText: text}); console.log('  ', name, 'rows', await row.count());
    if (!await row.count()) continue;
    await row.first().click(); await w.waitForTimeout(1500); step('detail', (await w.locator('.change-list').innerText()).replace(/\s+/g, ' ').slice(0, 600)); await shot(w, `two-${n}-${name}`);
  }
}
await browser.close();
