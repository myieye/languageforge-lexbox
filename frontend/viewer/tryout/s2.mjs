import {start, shot, pick, field, T} from './lib.mjs';
const {browser, open} = await start();
for (const [word, file, edit] of [['maji','second.png',false],['maji','third é.png',false],['mbuzi','second.png',true]]) {
  const p = await open('/project/farm/browse'); await p.waitForTimeout(4000); await pick(p,word); const f=field(p,'pictures');
  if (edit) { await f.getByRole('button',{name:'Picture actions'}).first().click(); await p.getByRole('menuitem',{name:'Edit'}).click(); await p.getByRole('dialog').getByRole('button',{name:'Submit'}).click(); await p.waitForTimeout(800); }
  console.log(word,file,'inputs',await f.locator('input[type=file]').count(), 'inputs on page', await p.locator('input[type=file]').count());
  const [fc] = await Promise.all([p.waitForEvent('filechooser',{timeout:4000}), f.getByRole('button',{name:'Picture', exact:true}).click()]);
  await fc.setFiles(T+'/media/'+file); await p.waitForTimeout(1500);
  console.log(' dialogs', await p.getByRole('dialog').count(), await p.getByRole('dialog').allInnerTexts(), p.errs.slice(0,3)); await shot(p,'addpic-'+word+(edit?'e':'')); await p.close();
}
await browser.close();
