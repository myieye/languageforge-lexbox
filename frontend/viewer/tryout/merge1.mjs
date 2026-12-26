// A word that is open in one window is merged; unsaved text, comments, the deleted list, activity
import {start, shot, pick, field, type, api, steps, J} from './libm.mjs';
const {browser, open} = await start();
const u='/project/lab/browse'; const ids = Object.fromEntries((await api('Harmony','lab','entries')).map(e=>[e.lexemeForm.seh,e.id]));
const post = p => api('Harmony','lab',p,{method:'POST'});
const a = await open(u), b = await open(u); await a.waitForTimeout(6000); a.setDefaultTimeout(8000); b.setDefaultTimeout(8000); await shot(a,'m0');
const step = steps(a);
await step('1 A types in the word that gets merged, B has the other one open', async()=>{
  await pick(a,'nyumba'); await pick(b,'mbuzi'); await a.bringToFront();
  await type(a,'gloss','house UNSAVED');
  const r = await post(`lab/merge?source=${ids.nyumba}&target=${ids.mbuzi}&combine=true`); J(' merged', r.senses?.map(s=>s.gloss) ?? r);
  await a.waitForTimeout(1500); await shot(a,'m1a'); await shot(b,'m1b');
  J(' A url', a.url()); J(' A gloss fields', await field(a,'gloss').count()); await a.keyboard.press('Tab'); await a.waitForTimeout(1500); await shot(a,'m1c');
  J(' text', (await a.locator('body').innerText()).slice(0,900));
  J(' B captions', (await field(b,'pictures').allInnerTexts()).join('|')); J(' B examples', await b.locator('[data-field-id="sentence"]').count());
  J(' stored', (await api('Harmony','lab','entry/'+ids.mbuzi)).senses.map(s=>s.gloss));
});
J('errs a',a.errs); J('errs b',b.errs); await browser.close();
