// switch projects while something is typed or being saved
import {start,shot,sleep,log,btns,find,words,fld,PORT,open} from './lib.mjs';
const b=await start('B'); const p=b.page; await p.goto('/'); await sleep(2500);
if(!(await p.getByRole('link',{name:/example/i}).count())){await p.getByRole('button',{name:'Create Example Project'}).click(); await sleep(6000);} log(await p.getByRole('link').allInnerTexts()); 
const other=(await p.getByRole('link').allInnerTexts()).map(t=>t.split('\n')[0]).find(t=>t&&t!=='lab'); const code=((await p.getByRole('link',{name:other}).getAttribute('href'))??'').split('/').filter(Boolean).pop(); log('other',other,code);
const g=async(c,path)=>(await fetch(`http://localhost:${PORT.B}/api/mini-lcm/Harmony/${c}/${path}`)).json();
const oe=await g(code,'entries?count=1000'); log(oe.length,'words',JSON.stringify(oe[0]).slice(0,300));
const T=(await find('B','moto'))[0];
const sw=async(to)=>{await p.locator('button:has(.i-mdi-chevron-down)').first().click(); await sleep(400); await p.getByRole('menuitem',{name:to}).or(p.getByRole('option',{name:to})).or(p.getByRole('link',{name:to})).first().click();};
for(let i=0;i<4;i++){
  await open(p,T.id); const f=fld(p,'definition'); await f.click(); await p.keyboard.press('ControlOrMeta+a'); await p.keyboard.type('sw'+i+' text'); if(i==0){await p.locator('button:has(.i-mdi-chevron-down)').first().click(); await sleep(400); await shot(p,'sw-menu'); await p.keyboard.press('Escape');await f.click();await p.keyboard.type('!');}
  await sw(other); await sleep([0,200,1000,2000][i]); 
  await p.waitForURL(u=>!u.pathname.includes('/lab/')).catch(()=>{}); await sleep(1500); log(i,p.url(),'saved',JSON.stringify((await find('B','moto'))[0].senses[0].definition),'toast',await p.locator('[data-sonner-toast]').allInnerTexts());
  if(i==0) await shot(p,'sw-0');
}
// in the other project the same, back to lab at once
await p.goto(`/project/${code}/browse?entryId=${oe[0].id}&entryOpen=true`); await p.locator('[data-field-id="lexemeForm"]').first().waitFor(); await sleep(800);
await fld(p,'lexemeForm').click(); await p.keyboard.press('End'); await p.keyboard.type('ZZ'); await sw('lab'); await sleep(1500); log(p.url(), JSON.stringify((await g(code,'entries?count=1000')).find(e=>e.id===oe[0].id).lexemeForm)); await shot(p,'sw-1');
// back button
await p.goBack(); await sleep(2500); log(p.url()); await shot(p,'sw-2'); 
await b.ctx.close();
