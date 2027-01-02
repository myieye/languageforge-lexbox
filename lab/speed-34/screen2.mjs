import {start,sleep,S} from './lib.mjs'; import fs from 'node:fs';
const [app,runs,kind='crdt',from='0']=process.argv.slice(2); const only=process.env.STEPS?.split('|');
for(let run=+from;run<+runs+ +from;run++){
  const a=await start(app,{fw:kind==='fw'}); const {page,url}=a; const r={app,kind,run,load:+fs.readFileSync('/proc/loadavg','utf8').split(' ')[0]}; const errs=[];
  page.on('pageerror',e=>errs.push(e.message.slice(0,150)));
  await page.addInitScript(()=>{window.__o=new Map();window.__calls=[];const o=console.debug.bind(console),e=console.error.bind(console);
    const name=m=>/^\[Dotnet Proxy\] (?:Calling )?(\w+) method (\w+)/.exec(m); const end=m=>{const n=name(m)?.[2];const l=window.__o.get(n);if(l?.length)l.shift();const c=window.__calls.find(c=>c.n===n&&!c.e);if(c)c.e=performance.now()};
    console.debug=(m,...a)=>{if(typeof m==='string'&&m.startsWith('[Dotnet Proxy]')){if(m.includes('returned'))end(m);else{const n=name(m)?.[2];if(!window.__o.has(n))window.__o.set(n,[]);window.__o.get(n).push(performance.now());window.__calls.push({n,s:performance.now()})}}};
    console.error=(m,...a)=>{if(typeof m==='string'&&m.startsWith('[Dotnet Proxy]'))end(m);e(m,...a)};
    window.__open=()=>[...window.__o].filter(([n,l])=>l.length&&!/nextevent|wait|subscribe/i.test(n)).map(([n])=>n)});
  const T='[role="table"],[role="grid"]'; const table=page.locator(T).first();
  const rowsReady=()=>{const t=document.querySelector('[role="table"],[role="grid"]');if(!t)return false;const b=t.getBoundingClientRect();const rows=[...t.querySelectorAll('[role="row"]')].filter(x=>{const y=x.getBoundingClientRect();return y.height&&y.bottom>b.top&&y.top<b.bottom});return rows.length>0&&rows.every(x=>!x.querySelector('[data-skeleton]')&&x.textContent.trim())};
  const listReady=()=>page.waitForFunction(rowsReady,null,{timeout:60000,polling:10});
  // quiet: no call under way for 80 ms; the time that counts is when the last one ended
  const quiet=()=>page.waitForFunction(()=>{const n=performance.now();if(window.__open().length){window.__q=n;return false}return n-(window.__q??0)>150},null,{timeout:60000,polling:20});
  const step=async(name,act,done=listReady)=>{ if(only&&!only.some(o=>name.includes(o))) {await act();await done();await quiet();return;}
    await quiet(); await sleep(400); await page.evaluate(()=>{window.__calls=[]}); const c=a.cpu(),t=performance.now();
    try{await act(); await done(); const ms=Math.round(performance.now()-t); await sleep(60); await quiet(); const all=Math.round(performance.now()-t-150);
      const calls=await page.evaluate(()=>window.__calls.map(c=>c.n+' '+Math.round((c.e??performance.now())-c.s)));
      r[name]={ms,all,cpu:a.cpu()-c,slow:calls.filter(x=>+x.split(' ')[1]>150).join(', '),n:calls.length};const v=r[name];console.log(kind,app,run,name.padEnd(36),v.ms,v.all,'cpu',v.cpu,'n'+v.n,v.slow);}
    catch(e){console.log(kind,app,run,name,'ERR',e.message.split('\n').slice(0,3).join(' ').slice(0,300));r[name]={err:e.message.split('\n')[0].slice(0,120)};await page.screenshot({path:`${S}/scr/err-${app}-${name.replace(/\W/g,'')}.png`}); await page.keyboard.press('Escape');}
  };
  const first=()=>page.evaluate(()=>document.querySelector('[role="table"] [role="row"],[role="grid"] [role="row"]')?.textContent);
  const LIST=/^(GetEntries|SearchEntries|GetEntryRows|GetGlossRows)$/;
  // the list was asked for since the step began, and every answer is there
  const changed=async(act)=>{await page.evaluate(()=>{window.__calls=[]});await act();await page.waitForFunction(()=>{const l=window.__calls.filter(c=>/^(GetEntries|SearchEntries|GetEntryRows|GetGlossRows)$/.test(c.n));return l.length&&l.every(c=>c.e)&&!window.__open().some(n=>/^(GetEntries|SearchEntries|GetEntryRows|GetGlossRows)$/.test(n))},null,{timeout:60000,polling:10});};
  const nav=async(name,ready)=>step('page: '+name,()=>page.getByRole('button',{name:new RegExp('^'+name)}).or(page.getByRole('link',{name:new RegExp('^'+name)})).first().click(),ready);
  const text=t=>()=>page.getByText(t).first().waitFor();
  const missing=async(label)=>{await page.getByRole('button',{name:'Toggle filters'}).click();await page.getByRole('combobox').or(page.getByRole('button')).filter({hasText:/missing/i}).last().click();
     await step('filter: missing '+label,()=>changed(()=>page.getByRole('option',{name:label,exact:true}).click())); await page.keyboard.press('Escape');await sleep(200);await page.keyboard.press('Escape');};
  try{
    await page.goto(url); const link=page.locator('a[href*="/project/"],a[href*="fwdata"]').first(); await link.waitFor();
    await step('open',()=>link.click());
    const search=page.getByRole('textbox',{name:/filter|search/i}).first();
    await step('first key in search',async()=>{await search.click();await changed(()=>page.keyboard.type('m'))});
    await step('search mbo',()=>changed(()=>page.keyboard.type('bo')));
    await step('clear search',()=>changed(()=>search.fill('')));
    for(const l of ['Example sentences','Example translations','Part of speech']) await missing(l);
    await page.getByRole('button',{name:'Toggle filters'}).click(); await step('reset filters',()=>changed(()=>page.getByRole('button',{name:/^Reset/}).first().click())); await page.keyboard.press('Escape');
    const scrollTo=f=>page.evaluate(f=>{const t=document.querySelector('[role="table"],[role="grid"]');const e=[t,...t.querySelectorAll('*')].find(x=>x.scrollHeight>x.clientHeight+5000)??t.parentElement;e.scrollTop=e.scrollHeight*f},f);
    await step('scroll to the middle',()=>scrollTo(.5).then(()=>sleep(60))); await step('scroll to the end',()=>scrollTo(1).then(()=>sleep(60))); await step('scroll back',()=>scrollTo(0).then(()=>sleep(60)));
    const val=(f,sel='')=>page.locator(`[data-field-id="${f}"] input,[data-field-id="${f}"] [contenteditable="true"]`);
    const field=()=>page.waitForFunction(()=>{const i=document.querySelector('[data-field-id="lexemeForm"] input,[data-field-id="lexemeForm"] [contenteditable="true"]');return i&&i.getClientRects().length>0},null,{timeout:60000,polling:10});
    await step('open a word',()=>table.locator('[role="row"]').nth(3).click(),field);
    await step('open the next word',async()=>{const v=await val('lexemeForm').first().inputValue().catch(()=>'');await table.locator('[role="row"]').nth(4).click();await page.waitForFunction(v=>document.querySelector('[data-field-id="lexemeForm"] input')?.value!==v,v,{polling:10,timeout:20000}).catch(()=>{})},field);
    const gloss=val('gloss').first();
    const keyTimes=async(loc)=>{await loc.click();await page.evaluate(()=>{window.__k=[];window.__kf=e=>{const s=e.timeStamp;requestAnimationFrame(()=>setTimeout(()=>window.__k.push(Math.round(performance.now()-s)),0))};document.addEventListener('keydown',window.__kf,true)});
      await page.keyboard.type('abcdefgh',{delay:120});await sleep(200);return page.evaluate(()=>{document.removeEventListener('keydown',window.__kf,true);return window.__k})};
    r.keys=await keyTimes(gloss); console.log(app,run,'keys in gloss',r.keys.join(' '));
    await step('save a gloss',async()=>{await gloss.click();await page.keyboard.type('x');await page.keyboard.press('Tab')},()=>page.waitForFunction(()=>window.__calls.some(c=>/^update/i.test(c.n)&&c.e),null,{timeout:20000,polling:10}));
    await step('rename the word',async()=>{await val('lexemeForm').first().click();await page.keyboard.type('x');await page.keyboard.press('Tab')},()=>page.waitForFunction(()=>window.__calls.some(c=>/^update/i.test(c.n)&&c.e),null,{timeout:20000,polling:10}));
    await nav('Dashboard',()=>page.waitForFunction(()=>window.__calls.length>5&&!window.__open().length&&!document.querySelector('[data-skeleton],.animate-pulse'),null,{polling:10,timeout:60000})); await nav('Tasks',()=>page.waitForFunction(()=>document.body.innerText.match(/words to go|entries to go/g)?.length>1&&!window.__open().includes('CountEntries'),null,{polling:10,timeout:60000})); 
    await step('open a task',()=>page.getByText('Example sentence',{exact:true}).last().click(),()=>page.getByText(/words to go|entries to go/).last().waitFor().then(listReady)); await step('task: open the first word',()=>table.locator('[role="row"]').first().click(),()=>page.locator('[role="dialog"] input,[role="dialog"] textarea,[role="dialog"] [contenteditable="true"]').first().waitFor()); await page.screenshot({path:`${S}/scr/${app}-task.png`}); await page.keyboard.press('Escape'); await sleep(500);
    await nav('Activity',()=>page.waitForFunction(()=>document.querySelectorAll('[role="row"],[role="listitem"],li').length>3,null,{polling:10,timeout:60000}).catch(()=>{})); await page.screenshot({path:`${S}/scr/${app}-act.png`});
    if(app==='new'&&kind!=='fw'){await nav('Meaning index',()=>sleep(300));await page.screenshot({path:`${S}/scr/mi.png`});}
    await nav('Browse',listReady);
    await search.fill('');await sleep(800);
    await table.locator('[role="row"]').nth(2).click(); await field(); await quiet();
    await step('delete a meaning',async()=>{await (app==='new'?page.getByRole('button',{name:/^Delete Meaning 1/}):page.locator('button:has(.i-mdi-trash-can),button:has(.i-mdi-delete)').first()).click();await page.getByRole('alertdialog').getByRole('button',{name:/^Delete/}).click()},()=>page.waitForFunction(()=>window.__calls.some(c=>/^(delete|update)/i.test(c.n)&&c.e),null,{timeout:20000,polling:10}));
    if(app==='new'&&kind!=='fw'){await step('restore the meaning',()=>page.locator('[data-sonner-toast]').getByRole('button',{name:'Restore'}).first().click(),()=>page.waitForFunction(()=>window.__calls.some(c=>/restore/i.test(c.n)&&c.e),null,{timeout:20000,polling:10}));}
    const menu=()=>page.locator('header button').filter({has:page.locator('.i-mdi-dots-vertical')}).last().click();
    if(kind!=='fw')await step('history of the word',async()=>{await menu();await page.getByRole('menuitem',{name:/history/i}).click()},()=>page.waitForFunction(()=>document.querySelectorAll('[role="dialog"] [role="row"]').length>0,null,{polling:10,timeout:30000}));
    await page.keyboard.press('Escape');await sleep(400);
    if(app==='new'){
      await step('merge: open the picker',async()=>{await menu();await page.getByRole('menuitem',{name:/Merge with/i}).click()},()=>page.getByRole('dialog').getByRole('textbox').first().waitFor()); await page.keyboard.type('mbo');
      await step('merge: find mbo',async()=>{},()=>page.getByTestId('merge-candidate').first().waitFor()); await step('merge: compare',()=>page.getByTestId('merge-candidate').first().click(),()=>page.getByRole('button',{name:'Merge words'}).waitFor());
      await step('merge',()=>page.getByRole('button',{name:'Merge words'}).click(),()=>page.waitForFunction(()=>window.__calls.some(c=>/merge/i.test(c.n)&&c.e),null,{timeout:30000,polling:10})); await page.screenshot({path:`${S}/scr/merged.png`});
      if(kind!=='fw')await step('undo the merge',()=>page.locator('[data-sonner-toast]').getByRole('button',{name:/Undo/}).first().click(),()=>page.waitForFunction(()=>window.__calls.some(c=>/undo|restore/i.test(c.n)&&c.e),null,{timeout:30000,polling:10}));
      if(kind!=='fw')await step('Meaning index, middle',()=>nav('Meaning index',()=>sleep(300)).then(()=>scrollTo(.5)).then(()=>sleep(60))); await nav('Browse',listReady);
    }
    await step('delete the word',async()=>{await table.locator('[role="row"]').nth(3).click({button:'right'});await page.getByRole('menuitem',{name:/^Delete/}).click();await page.getByRole('alertdialog').getByRole('button',{name:/^Delete/}).click()},()=>page.waitForFunction(()=>window.__calls.some(c=>/^delete/i.test(c.n)&&c.e),null,{timeout:20000,polling:10}));

    r.mem={rss:a.rss(),peak:a.rss('VmHWM'),heap:await a.heap()}; r.errs=errs;
  }catch(e){r.fail=e.message.slice(0,300)+(e.stack.match(/screen2.mjs:\d+/g)||[]).join(' ')+' OPEN '+await page.evaluate(()=>window.__open().join()).catch(()=>'');await page.screenshot({path:`${S}/scr/fail-${app}.png`})}
  finally{fs.appendFileSync(`${S}/out/screen-${kind}-${app}.jsonl`,JSON.stringify(r)+'\n');await a.stop()}
  console.log(app,run,JSON.stringify({mem:r.mem,errs:r.errs,fail:r.fail}));
}
