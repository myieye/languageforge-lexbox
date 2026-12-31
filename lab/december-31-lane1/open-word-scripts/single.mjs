// The only text of a custom field, written in another language while the own save is on its way
import {App, repo, wait} from './app.mjs';
import {createRequire} from 'node:module';
import {copyFileSync, mkdirSync} from 'node:fs';
const {chromium} = createRequire(repo + '/frontend/viewer/package.json')('@playwright/test');
const dir = '/tmp/run/ro/app'; const app = new App(5996, dir + '/single'); await app.start({fresh: true}); app.addProject(dir + '/template', 'one');
const id = '8926d530-d036-5988-895c-1783a5881019', field = `[data-field-id="custom-${id}"]`;
const browser = await chromium.launch({executablePath: '/opt/pw-browsers/chromium'}); const p = await browser.newPage({viewport: {width: 1300, height: 900}});
let held; await p.routeWebSocket(/_blazor/, (ws) => { const s = ws.connectToServer(); ws.onMessage((m) => { const go = () => s.send(m); if (held && (held.length || Buffer.from(m).toString('latin1', 0, 400).includes('UpdateEntry'))) held.push(go); else go(); }); s.onMessage((m) => ws.send(m)); });
const word = (await app.api('one', 'GET', 'entries?count=99')).find((e) => e.customFields);
await p.goto(`${app.url}/project/one/browse?entryId=${word.id}&entryOpen=true`);
const box = p.locator(`${field} input, ${field} [contenteditable="true"]`).first(); await box.waitFor(); await wait(500);
held = []; await box.click(); await p.keyboard.press('Control+a'); await p.keyboard.type('mine'); await p.evaluate(() => document.activeElement.blur()); while (!held.length) await wait(50);
const after = structuredClone(word); after.customFields.texts[id] = {fr: {spans: [{text: 'theirs', ws: 'fr'}]}};
await app.api('one', 'PUT', 'entry/' + word.id, {before: word, after});
const h = held; held = undefined; h.forEach((go) => go()); await wait(1500);
console.log('stored', JSON.stringify((await app.api('one', 'GET', 'entry/' + word.id)).customFields.texts[id]));
console.log('shown', (await p.locator('[role=status], [data-sonner-toast]').allInnerTexts()).filter(Boolean));
await p.screenshot({path: '/tmp/run/ro/single.png'}); await browser.close(); await app.kill();
