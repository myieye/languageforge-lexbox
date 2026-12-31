// node pages.mjs <kind> <seed> <count> [browser] [port]: two windows on one word, several fields, pages that close or reload
import {App, repo, wait} from './app.mjs';
import {createRequire} from 'node:module';
import {mkdirSync, copyFileSync, cpSync, existsSync} from 'node:fs';
const pw = createRequire(repo + '/frontend/viewer/package.json')('@playwright/test');
const [kind = 'Harmony', first = '1', count = '3', browserName = 'chromium', port = '5991'] = process.argv.slice(2);
const dir = '/tmp/run/ro/app'; mkdirSync(dir, {recursive: true});
if (!existsSync(dir + '/template.sqlite')) { copyFileSync('/tmp/run/ow-robot/template.sqlite', dir + '/template.sqlite'); cpSync('/tmp/run/ow-robot/template-fw', dir + '/template-fw', {recursive: true}); cpSync('/tmp/run/ow-robot/seed/templates', dir + '/seed/templates', {recursive: true}); }
const app = new App(+port, `${dir}/${kind}-${port}`, kind);
await app.start({fresh: true});
const browser = await pw[browserName].launch(browserName === 'chromium' ? {executablePath: '/opt/pw-browsers/chromium'} : {});
const FIELDS = ['lexemeForm', 'gloss', 'definition', 'note', 'sentence', 'translations', 'gloss#1', 'custom-8926d530-d036-5988-895c-1783a5881019', 'custom-379e7589-2f75-5077-b619-ee916b14e62b', 'custom-6eea91c0-3041-5ffa-8b62-0e6415ed056d'].filter((f) => kind === 'Harmony' || !f.startsWith('custom'));
const totals = {writes: 0, replacedUnseen: 0, gap: 0, bad: 0, ownLost: 0};
for (let seed = +first; seed < +first + +count; seed++) {
  let state = (process.env.SAME || process.env.ONE ? 51 : seed) * 7919 + 1; const random = () => (state = (state * 48271) % 2147483647) / 2147483647; const pick = (a) => a[Math.floor(random() * a.length)];
  const code = 'r' + seed; app.addProject(dir + '/template', code);
  const words = (await app.api(code, 'GET', 'entries?count=1000')).filter((e) => e.senses[0]?.exampleSentences[0]?.translations?.length);
  const word = words[0]; const url = `${app.url}${app.base}/${code}/browse?entryId=${word.id}&entryOpen=true`;
  const writes = [], told = new Set(), typedOver = new Set(); let n = 0;
  const at = (p, key) => { const [f, n = 0] = key.split('#'); return p.locator(`[data-field-id="${f}"] input, [data-field-id="${f}"] [contenteditable="true"]`).nth(+n); };
  const value = (p, f) => at(p, f).evaluate((e) => e.value ?? e.innerText);
  async function open(w) {
    const c = await browser.newContext({viewport: {width: 1300, height: 900}}); const p = await c.newPage(); p.setDefaultTimeout(20000);
    await p.route(/\.js/, async (r) => { const a = await r.fetch(); await r.fulfill({response: a, body: (await a.text()).replace('if (replaced) fields.show(', 'window.__log?.push("SAVE " + JSON.stringify([before.lexemeForm, after.lexemeForm, replaced?.lexemeForm]));if (replaced) fields.show(')}); });
    await p.exposeFunction('__told', (t) => { for (const m of t.match(/q\d+q/g) ?? []) told.add(m); });
    await p.addInitScript(() => setInterval(() => { const t = [...document.querySelectorAll('[role=status], [data-sonner-toast]')].map((e) => e.innerText).join(' '); if (/q\d+q/.test(t)) window.__told(t); }, 40));
    await p.addInitScript(() => { window.__log = []; let last = ''; const look = () => { const i = document.querySelector('[data-field-id="lexemeForm"] input'); const n = [...document.querySelectorAll('[role=status], [data-sonner-toast]')].map((e) => e.innerText).filter(Boolean).join('|').replace(/\s+/g, ' ').slice(0, 90); const now = (i?.value ?? '-') + ' / ' + n; if (now !== last) window.__log.push(Math.round(performance.now()) + ' ' + (last = now)); }; new MutationObserver(look).observe(document, {subtree: true, childList: true, characterData: true, attributes: true}); setInterval(look, 4); });
    await p.exposeFunction('__typedOver', (t) => { for (const m of t.match(/q\d+q/g) ?? []) typedOver.add(w + m); });
    await p.addInitScript(() => addEventListener('keydown', (e) => window.__typedOver(e.target.value ?? e.target.innerText ?? ''), true));
    await p.goto(url); await at(p, 'gloss').waitFor(); await wait(500); return p;
  }
  const pages = [await open(0), await open(1)];
  async function act(w, field) {
    let p = pages[w]; const token = `q${seed}${String(++n).padStart(3, '0')}q`, how = process.env.SAME ? (random(), 'leave') : pick(['leave', 'leave', 'leave', 'close', 'reload', 'tab']), slow = random() < 0.4;
    const box = at(p, field); await box.click(); const seen = await value(p, field);
    await p.keyboard.press('Control+a'); await p.keyboard.type(token, {delay: slow ? 40 : 0});
    const over = await value(p, field); const write = {w, field, token, seen, how, over, t: Date.now()}; writes.push(write);
    if (how === 'tab') await p.keyboard.press('Tab');
    else if (how === 'leave') await p.evaluate(() => document.activeElement.blur());
    else if (how === 'close') { await p.close({runBeforeUnload: true}); await p.context().close().catch(() => {}); pages[w] = await open(w); }
    else { await p.reload(); await at(p, 'gloss').waitFor(); await wait(400); }
  }
  for (let round = 0; round < +(process.env.ROUNDS ?? 9); round++) {
    const f = pick(FIELDS);
    await Promise.all([act(0, f), (async () => { await wait(process.env.SAME ? seed % 20 * 12 : Math.floor(random() * 250)); await act(1, random() < 0.75 ? f : pick(FIELDS)); })()]);
    if (random() < 0.5) await wait(900);
  }
  await wait(2500);
  const reader = await open(); const final = {}; for (const f of FIELDS) final[f] = await value(reader, f);
  let bad = 0;
  for (const [i, x] of writes.entries()) {
    totals.writes++;
    if (final[x.field].includes(x.token) || told.has(x.token)) { if (told.has(x.token)) totals.replacedUnseen++; continue; }
    const later = writes.slice(i + 1).filter((y) => y.field === x.field), beside = writes.filter((y) => y.field === x.field && y.w !== x.w && Math.abs(writes.indexOf(y) - i) <= 1);
    if (later.some((y) => y.w === x.w || y.seen.includes(x.token))) { if (!later.concat(beside).length) bad++; if (later.some((y) => y.seen.includes(x.token))) continue; }
    if (beside.some((y) => { const next = writes.slice(writes.indexOf(y)).find((z) => z.w === y.w && /close|reload/.test(z.how)); return next && next.t - y.t < 2500 && (next === y || (console.log(seed, 'page gone', next.t - y.t, 'ms after its save'), true)); })) { totals.gap++; continue; }
    if (later.some((y) => y.seen.includes(x.token))) continue;
    if (typedOver.has((1 - x.w) + x.token)) { totals.typedOver = (totals.typedOver ?? 0) + 1; console.log(seed, 'typed over', x.token); if (!process.env.STRICT) continue; }
    bad++; console.log(seed, 'UNEXPLAINED', JSON.stringify(x), 'final', final[x.field], 'beside', JSON.stringify(beside));
  }
  for (const f of FIELDS) { const mine = writes.filter((x) => x.field === f); if (mine.length && !mine.some((x) => final[f].includes(x.token))) { totals.ownLost++; console.log(seed, 'NOTHING STORED', f, final[f], JSON.stringify(mine)); } }
  totals.bad += bad; if (bad) for (const p of pages) console.log(JSON.stringify(await p.evaluate(() => window.__log.slice(-20)), null, 1)); if (bad) for (const [i, p] of pages.entries()) await p.screenshot({path: `/tmp/run/ro/bad-${seed}-${i}.png`}); for (const p of [...pages, reader]) await p.context().close();
  console.log(seed, 'done', JSON.stringify(totals));
}
if (process.env.PLANT) console.log('planted', globalThis.planted); await browser.close(); await app.kill();
