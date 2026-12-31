import {start,sleep,S} from './lib.mjs'; import fs from 'node:fs';
const [,,app,mins,bin]=process.argv; const a=await start(app,{bin:bin??`app-${app}`,data:`${S}/w-soak-${app}`,port:app==='dev'?18201:18202}); const {page,url}=a; let errs=0; page.on('pageerror',()=>errs++);
await page.goto(url); await page.locator('a[href*="/project/"]').first().click(); await sleep(6000); page.setDefaultTimeout(6000);
const cdp=await page.context().newCDPSession(page); const t=page.locator('[role="table"],[role="grid"]').first(); const nav=n=>page.getByRole('button',{name:new RegExp('^'+n)}).or(page.getByRole('link',{name:new RegExp('^'+n)})).first().click();
const search=page.getByRole('textbox',{name:/filter|search/i}).first(); const words=['mbo','nga','k','sha','ti','ba','ndi','zu']; let n=0,bad=0; const end=Date.now()+mins*60000; let next=0;
while(Date.now()<end){ n++;
  try{ await search.fill(words[n%8]); await sleep(900); await t.locator('[role="row"]').nth(n%5).click(); await sleep(500); const g=page.locator('[data-field-id="gloss"] input').first(); if(await g.count()){await g.click();await page.keyboard.type('s');await page.keyboard.press('Tab');await sleep(300);}
    await search.fill(''); await sleep(500); await page.evaluate(f=>{const t=document.querySelector('[role="table"],[role="grid"]');const e=[t,...t.querySelectorAll('*')].find(x=>x.scrollHeight>x.clientHeight+5000)??t.parentElement;e.scrollTop=e.scrollHeight*f},(n*37%100)/100); await sleep(500);
    if(n%4===0){await nav('Activity');await sleep(900);await nav('Dashboard');await sleep(1500);await nav('Browse');await sleep(600);}
  }catch(e){bad++;await page.keyboard.press('Escape');await nav('Browse').catch(()=>{});}
  if(Date.now()>next){next=Date.now()+120000;await cdp.send('HeapProfiler.collectGarbage');console.log(app,Math.round((Date.now()-end)/60000+ +mins)+'min','loops',n,'bad',bad,'rss',a.rss(),'heap',await a.heap(),'nodes',await page.evaluate(()=>document.querySelectorAll('*').length),'errs',errs)}
}
await cdp.send('HeapProfiler.collectGarbage');console.log(app,'end loops',n,'bad',bad,'rss',a.rss(),'heap',await a.heap()); await a.stop();
