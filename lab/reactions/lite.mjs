import {createRequire} from 'module';
const require = createRequire('/home/user/wt/mergescreens/frontend/viewer/package.json');
const {chromium} = require('@playwright/test');
const A = 'http://localhost:5397', B = 'http://localhost:5398', FOLDER = '/tmp/run/ms-app/folder', SHOTS = '/tmp/run/ms-app/shots';
const browser = await chromium.launch({executablePath: '/opt/pw-browsers/chromium'});
const ctx = {locale: 'en-US', viewport: {width: 1300, height: 850}};
const step = (...x) => console.log('-', ...x);
async function open(url, name) {
  const page = await (await browser.newContext(ctx)).newPage();
  page.on('pageerror', e => console.log(`!! ${name} pageerror`, e.message.slice(0, 300)));
  page.on('console', m => { if (m.type() === 'error' && !/favicon|404|WebSocket/.test(m.text())) console.log(`!! ${name} console`, m.text().slice(0, 300)); });
  await page.goto(url);
  await page.waitForFunction(() => window.lexbox?.ServiceProvider, null, {timeout: 60000});
  return page;
}
const svc = (page, s, m, ...a) => page.evaluate(async ([s, m, a]) => window.lexbox.ServiceProvider.getService(s)[m](...a), [s, m, a]);
const ready = async (page, code, kind = 'crdt') => { page.scope = [code, kind]; await page.waitForFunction(() => window.lexbox?.ServiceProvider, null, {timeout: 60000}); };
const call = (page, part, m, ...a) => page.evaluate(async ([[code, kind], part, m, a]) => {
  const p = window.lexbox.ServiceProvider.getService('ProjectServicesProvider');
  window.__s ??= kind === 'crdt' ? await p.openCrdtProject(code) : await p.openFwDataProject(code);
  return await window.__s[part].invokeMethodAsync(m[0].toUpperCase() + m.slice(1), ...a) ?? undefined;
}, [page.scope, part, m, a]);
const api = (page, m, ...a) => call(page, 'miniLcm', m, ...a);
const numbers = async (page, ids) => { const o = []; for (const [n, id] of Object.entries(ids)) { const e = await api(page, 'getEntry', id); o.push(`${n}:${e ? `#${e.homographNumber} (${e.senses.map(s => s.gloss.en).join('|')})${e.note?.en ? ' note=' + e.note.en.spans.map(s => s.text).join('') : ''}` : 'gone'}`); } return o.join('  '); };
const shot = (page, n) => page.screenshot({path: `${SHOTS}/${n}.png`});
export {ready, call, browser, open, svc, api, numbers, shot, step, A, B, FOLDER};
