import {createRequire} from 'module'; import {spawn} from 'child_process'; import fs from 'fs';
const require = createRequire('/home/user/wt/letters/frontend/viewer/package.json');
const {chromium} = require('@playwright/test');
const S = import.meta.dirname, SLOW = +(process.argv[2] ?? 5), REPS = +(process.argv[3] ?? 7), SIZES = (process.argv[4] ?? '1500,20000').split(',');
const PORT = {with: 5441, without: 5442};
const sleep = ms => new Promise(r => setTimeout(r, ms));
const med = a => { a = a.filter(x => x != null).sort((x, y) => x - y); return a.length ? Math.round(a[a.length >> 1]) : null; };
const pct = (a, p) => { a = [...a].sort((x, y) => x - y); return Math.round(a[Math.min(a.length - 1, Math.floor(a.length * p))]); };
const procs = {};
async function start(v) {
  const p = spawn(`${S}/start.sh`, [v, String(PORT[v])], {stdio: 'ignore'}); procs[v] = {p};
  for (let i = 0; i < 100; i++) { try { if ((await fetch(`http://127.0.0.1:${PORT[v]}/`)).ok) break; } catch { /* not up */ } await sleep(300); }
  if (SLOW > 1) procs[v].slow = spawn('python3', [`${S}/slow.py`, String(p.pid), String(SLOW)], {stdio: 'inherit'});
}
function stop(v) { const {p, slow} = procs[v]; slow?.kill('SIGINT'); setTimeout(() => { try { process.kill(p.pid, 'SIGCONT'); process.kill(p.pid, 'SIGTERM'); } catch { /* gone */ } }, 300); }
const init = () => {
  window.__calls = [];
  const hook = setInterval(() => {
    const proto = window.DotNet?.DotNetObject?.prototype; if (!proto || proto.__hooked) return;
    proto.__hooked = true; clearInterval(hook);
    const real = proto.invokeMethodAsync;
    proto.invokeMethodAsync = function (name, ...a) { const c = {name, start: performance.now()}; window.__calls.push(c); const r = real.call(this, name, ...a); r.then(() => c.end = performance.now(), () => c.end = -1); return r; };
  }, 1);
  const first = () => { const row = document.querySelector('[role=row]:not([data-skeleton]) h2'); if (row?.textContent?.trim() && !window.__first) requestAnimationFrame(() => window.__first ??= performance.now());
    if (!window.__finder && document.querySelector('button[aria-label^="Go to letter"]')) window.__finder = performance.now(); if (!window.__first || !window.__finder) setTimeout(first, 4); };
  first();
};
const out = {};
const browser = await chromium.launch({executablePath: '/opt/pw-browsers/chromium'});
const put = (v, n, k, x) => { if (x == null) return; ((out[n] ??= {})[k] ??= {with: [], without: []})[v].push(...[x].flat()); };
const calls = (page, name) => page.evaluate(n => window.__calls.filter(c => c.name === n && c.end > 0).map(c => c.end - c.start), name);
async function run(v, n, rec) {
  const ctx = await browser.newContext({locale: 'en-US', viewport: {width: 1000, height: 740}});
  const page = await ctx.newPage(); const cdp = await ctx.newCDPSession(page);
  await page.addInitScript(init); await cdp.send('Emulation.setCPUThrottlingRate', {rate: SLOW});
  const url = `http://127.0.0.1:${PORT[v]}/project/lat${n}/browse`;
  await page.goto(url); await page.waitForFunction(() => window.__first, null, {timeout: 120000});
  // jump right away, while the letters are being worked out
  const jump = async (f) => page.evaluate(async f => { const list = [...document.querySelectorAll('[role=table] *')].find(e => e.scrollHeight > e.clientHeight * 3 && /auto|scroll/.test(getComputedStyle(e).overflowY));
    const t = performance.now(); list.scrollTop = list.scrollHeight * f; await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)));
    const box = list.getBoundingClientRect();
    const ok = () => { const rows = [...list.querySelectorAll('[role=row]')].filter(r => { const b = r.getBoundingClientRect(); return b.bottom > box.top + 5 && b.top < box.bottom - 5; }); return rows.length > 3 && rows.every(r => !r.hasAttribute('data-skeleton') && r.querySelector('h2')); };
    while (!ok()) { await new Promise(r => setTimeout(r, 4)); if (performance.now() - t > 60000) return null; } return performance.now() - t; }, f);
  const j1 = await jump(.6);
  if (v === 'with') await page.waitForFunction(() => window.__finder, null, {timeout: 60000});
  const [f, g] = await page.evaluate(() => [window.__first, window.__finder]);
  rec('first row', f); rec('letters shown', g); rec('jump right after loading', j1);
  await sleep(700);
  for (const x of [.2, .8, .4]) rec('jump later', await jump(x));
  await jump(0);
  const gaps = await page.evaluate(async () => { const list = [...document.querySelectorAll('[role=table] *')].find(e => e.scrollHeight > e.clientHeight * 3 && /auto|scroll/.test(getComputedStyle(e).overflowY));
    const g = []; let last = performance.now(); const end = last + 3000; while (performance.now() < end) { await new Promise(r => requestAnimationFrame(r)); const now = performance.now(); g.push(now - last); last = now; list.scrollTop += 60; } return g; });
  rec('scroll frame, median', pct(gaps, .5)); rec('scroll frame, 95%', pct(gaps, .95));
  // edit beside the list
  await jump(0); await page.locator('[role=row]:not([data-skeleton])').nth(2).click();
  const gloss = page.locator('input,[contenteditable=true]').filter({hasNot: page.locator('x')});
  await page.waitForFunction(() => [...document.querySelectorAll('input')].some(i => i.value.startsWith('gloss ')), null, {timeout: 60000});
  await page.evaluate(() => { [...document.querySelectorAll('input')].find(i => i.value.startsWith('gloss ')).setAttribute('data-bench', '1');
    window.__keys = []; document.addEventListener('keydown', () => { const t = performance.now(); requestAnimationFrame(() => { const c = new MessageChannel(); c.port1.onmessage = () => window.__keys.push(performance.now() - t); c.port2.postMessage(0); }); }, true); });
  const field = page.locator('[data-bench]'); await sleep(800);
  for (let k = 0; k < 4; k++) {
    // from the second round on, the letters are worked out again while typing
    await page.evaluate(() => { window.__calls = []; window.__keys = []; });
    await field.focus(); await page.keyboard.press('End');
    await page.keyboard.type('ab', {delay: 60}); const saveAt = await page.evaluate(() => performance.now());
    await page.keyboard.press('Tab');
    await page.waitForFunction(() => window.__calls.some(c => /^Update/.test(c.name) && c.end), null, {timeout: 60000});
    rec(k ? 'save again while the list refreshes' : 'save', await page.evaluate(() => { const c = window.__calls.find(c => /^Update/.test(c.name) && c.end); return c.end - c.start; }));
    // type on for 1.5 s, over the refresh
    await field.focus(); await page.evaluate(() => { window.__keys = []; }); await page.keyboard.type('cdefghijklmnopq', {delay: 90});
    rec('key to paint, median', pct(await page.evaluate(() => window.__keys), .5)); rec('key to paint, slowest', pct(await page.evaluate(() => window.__keys), 1));
  }
  await page.keyboard.press('Tab'); await sleep(2500);
  const c = await page.evaluate(() => window.__calls); 
  rec('call GetEntryLetters after edit', c.filter(x => x.name === 'GetEntryLetters' && x.end > 0).map(x => x.end - x.start));
  rec('call GetEntries after edit', c.filter(x => x.name === 'GetEntries' && x.end > 0).map(x => x.end - x.start));
  await field.evaluate(e => e.value).then(() => field.fill('gloss 1')); await page.keyboard.press('Tab'); await sleep(500);
  await ctx.close();
}
try {
  await start('with'); await start('without');
  for (const n of SIZES) {
    for (const v of ['with', 'without']) await run(v, n, () => {}); // warm up
    for (let i = 0; i < REPS; i++) for (const v of i % 2 ? ['without', 'with'] : ['with', 'without']) await run(v, n, (k, x) => put(v, n, k, x));
    for (const [k, r] of Object.entries(out[n])) console.log(`${n} | ${k} | with ${med(r.with)} (${Math.round(Math.min(...r.with))}-${Math.round(Math.max(...r.with))}) | without ${med(r.without)}${r.without.length ? ` (${Math.round(Math.min(...r.without))}-${Math.round(Math.max(...r.without))})` : ''}`);
  }
  fs.writeFileSync(`${S}/bench-${SLOW}.json`, JSON.stringify(out));
} catch (e) { console.log('!!', e.message.slice(0, 600)); } finally { await browser.close(); stop('with'); stop('without'); await sleep(1500); process.exit(); }
