import {start, shot, pick, field, entry, type, J, steps, B, api} from './lib.mjs';
const code = 'audone';
const {browser, open} = await start();
const p = await open(`/project/${code}/browse`), q = await open(`/project/${code}/browse`); await p.waitForTimeout(5000);
const step = steps(p);
const btn = (w, n) => w.getByRole('button', {name: n}).first();
const dlg = p.getByRole('dialog');
const rec = async () => { await dlg.locator('button:has(.i-mdi-microphone)').click(); await dlg.locator('.i-mdi-stop').waitFor(); await p.waitForTimeout(600); };
const stop = async () => { await dlg.locator('button:has(.i-mdi-stop)').click(); await btn(p,'Download').waitFor({timeout: 25000}); };
const id = async w => (await entry('Harmony', code, w)).id;
await pick(p, 'motoz'); await pick(q, 'motoz');
J('both kept', await entry('Harmony', code, 'motoz'));
await step('window 2 deletes the sense while window 1 records its sentence', async () => {
  await btn(field(p,'sentence'), /^Add audio/).click(); await rec();
  await btn(q,'Delete Meaning 1').click(); await q.getByRole('alertdialog').getByRole('button', {name: /delete/i}).last().click(); await q.waitForTimeout(1200);
  await p.getByRole('alert').filter({hasText: 'Download it'}).waitFor({timeout: 5000});
  await stop(); await shot(p, 'audw-p'); const d = p.waitForEvent('download'); await btn(p,'Download').click(); console.log('file', (await d).suggestedFilename());
  await btn(p,'Cancel').click(); await dlg.waitFor({state:'hidden'});
});
J('after', await entry('Harmony', code, 'motoz'));
await step('window 2 deletes the word while window 1 records', async () => {
  await btn(field(p,'lexemeForm'), /^Audio options/).click(); await p.getByText('Replace audio', {exact:true}).click(); await rec();
  await btn(q,'More options').click(); await q.getByRole('menuitem', {name: /delete/i}).first().click(); await q.getByRole('alertdialog').getByRole('button', {name: /delete/i}).last().click();
  await p.getByRole('alert').filter({hasText: 'Download it'}).waitFor({timeout: 5000}); await stop(); await btn(p,'Cancel').click(); await dlg.waitFor({state:'hidden'});
});
J('gone', await entry('Harmony', code, 'motoz'));
await step('mwezi: word and definition', async () => {
  await pick(p, 'mwezi'); await btn(field(p,'lexemeForm'), /^Add audio/).click(); await rec(); await stop(); await btn(p,'Save audio').click(); await dlg.waitFor({state:'hidden'});
  await btn(field(p,'sentence'), /^Add audio/).click(); await rec(); await stop(); await btn(p,'Save audio').click(); await dlg.waitFor({state:'hidden'}); await p.waitForTimeout(800);
});
J('mwezi', await entry('Harmony', code, 'mwezi'));
console.log([...p.errs, ...q.errs].filter(e => !/ResizeObserver|401|404/.test(e)).slice(0, 5));
await browser.close();
