import {start, shot, pick, field} from './libsr.mjs';
const {browser, open} = await start({phone: true});
const p = await open(`/project/audscripts/browse`); await p.waitForTimeout(4000); await pick(p, 'maji');
const show = async (l) => console.log(l, await p.evaluate(() => [...document.querySelectorAll('[data-field-id="sentence"], [data-field-id="lexemeForm"]')].map(f => f.dataset.fieldId + ': ' + [...f.querySelectorAll('button')].map(b => b.title || b.textContent.trim()).join(' | ') + ' audio=' + f.querySelectorAll('audio').length)));
await show('open'); await p.waitForTimeout(1500); await show('later');
await field(p,'lexemeForm').getByRole('button', {name: /^Audio options/}).click(); await p.getByText('Replace audio').click(); await p.waitForTimeout(800); await show('dialog');
await p.keyboard.press('Escape'); await p.waitForTimeout(800); await show('closed'); await shot(p, 'zz'); await browser.close();
