// node screen.mjs <dev|ours> <runs> : FwLiteWeb of that build, Release, on data-<build>/crdt.sqlite; one JSON line per run. Page not slowed down.
import {createRequire} from 'node:module'; import {spawn} from 'node:child_process'; import fs from 'node:fs';
const S=process.env.SPEED_DIR; const [app,runs,shot]=process.argv.slice(2);
const {chromium}=createRequire(process.env.REPO+'/frontend/viewer/package.json')('playwright');
const sleep=ms=>new Promise(r=>setTimeout(r,ms));
for(let run=0;run<+runs;run++){
  const data=`${S}/w-screen-${app}`; fs.rmSync(data,{recursive:true,force:true}); fs.mkdirSync(data); fs.copyFileSync(`${S}/data-${app}/crdt.sqlite`,`${data}/crdt.sqlite`);
  const port=18100+Math.floor(Math.random()*800);
  const env={...process.env,DOTNET_ROOT:'/root/.dotnet',ASPNETCORE_ENVIRONMENT:'Production',ASPNETCORE_URLS:`http://localhost:${port}`,http_ports:String(port),LcmCrdt__ProjectPath:data,FwDataBridge__ProjectsFolder:data+'/fw',FwLiteWeb__BaseDataDir:data,
    FwLiteWeb__OpenBrowser:'false',Analytics__Enabled:'false',FwLiteWeb__EnableFileLogging:'false',FwLite__UpdateCheckCondition:'Never',BROWSER:'/bin/true'};
  const log=fs.openSync(`${S}/out/screen-${app}.log`,'w'); const srv=spawn('/root/.dotnet/dotnet',['FwLiteWeb.dll'],{cwd:`${S}/app-${app}`,env,stdio:['pipe',log,log]});
  const cpu=()=>{const f=fs.readFileSync(`/proc/${srv.pid}/stat`,'utf8').split(') ')[1].split(' ');return (+f[11]+ +f[12])*10};
  const rss=()=>+/VmHWM:\s+(\d+)/.exec(fs.readFileSync(`/proc/${srv.pid}/status`,'utf8'))[1]>>10;
  let browser; try{
    for(const t=Date.now();;){try{if((await fetch(`http://localhost:${port}/health`)).ok)break}catch{} if(Date.now()-t>90000)throw new Error('server');await sleep(50)}
    browser=await chromium.launch({executablePath:'/opt/pw-browsers/chromium'}); const page=await (await browser.newContext({viewport:{width:1280,height:800},locale:'en-US'})).newPage();
    let rx=0; const cdp=await page.context().newCDPSession(page); await cdp.send('Network.enable'); cdp.on('Network.webSocketFrameReceived',e=>{rx+=e.response.payloadData.length});
    await page.addInitScript(()=>{window.__calls=[];const o=console.debug.bind(console);console.debug=(...a)=>{if(typeof a[0]==='string'&&a[0].startsWith('[Dotnet Proxy]')&&!a[0].includes('returned')){const r=/method (\w+)/.exec(a[0]);if(r)window.__calls.push(r[1])}}});
    const r={app,run,load:+fs.readFileSync('/proc/loadavg','utf8').split(' ')[0]};
    const table=page.locator('[role="table"]'); const calls=()=>page.evaluate(()=>{const c=window.__calls;window.__calls=[];return c});
    // every visible row has text and is no placeholder
    const settled=()=>page.waitForFunction(()=>{const t=document.querySelector('[role="table"]');if(!t)return false;const b=t.getBoundingClientRect();const rows=[...t.querySelectorAll('[role="row"]')].filter(x=>{const y=x.getBoundingClientRect();return y.bottom>b.top&&y.top<b.bottom});return rows.length>3&&rows.every(x=>!x.querySelector('[data-skeleton]')&&x.textContent.trim())},null,{timeout:90000,polling:20});
    const step=async(name,act,done)=>{await sleep(1500);await calls();rx=0;const c=cpu(),t=performance.now();await act();await done();const ms=Math.round(performance.now()-t);await sleep(1500);const list=await calls();r[name]={ms,srvCpu:cpu()-c,rx:rx>>10,calls:list.length,names:list.join(' ')}};
    await page.goto(`http://localhost:${port}/`); const link=page.locator('a[href^="/project/crdt"]').first(); await link.waitFor();
    await step('open, first in the process',()=>link.click(),settled);
    await page.evaluate(()=>window.lexbox.SvelteNavigate('/')); await link.waitFor();
    await step('open again',()=>link.click(),settled);
    const box=await table.boundingBox(); await page.mouse.move(box.x+box.width/2,box.y+box.height/2);
    await step('scroll a page',()=>page.mouse.wheel(0,3000).then(()=>sleep(30)),settled);
    await step('scroll to the middle',()=>page.evaluate(()=>{let e=document.querySelector('[role="table"]');while(e&&!(e.scrollHeight>e.clientHeight+500&&getComputedStyle(e).overflowY!=='visible'))e=e.parentElement;e??=[...document.querySelectorAll('[role="table"] *')].find(x=>x.scrollHeight>x.clientHeight+5000);e.scrollTop=e.scrollHeight/2}).then(()=>sleep(30)),settled);
    if(shot) await page.screenshot({path:`${S}/out/screen-${app}.png`});
    const field=()=>page.waitForFunction(()=>{const i=document.querySelector('[data-field-id="lexemeForm"] input,[data-field-id="lexemeForm"] [contenteditable="true"]');return i&&i.getClientRects().length>0},null,{timeout:60000,polling:20});
    await step('open a word',()=>table.locator('[role="row"]').nth(5).click(),field);
    const gloss=page.locator('[data-field-id="gloss"] input,[data-field-id="gloss"] [contenteditable="true"]').first();
    await step('edit a gloss',async()=>{await gloss.click();await page.keyboard.type('x');await page.keyboard.press('Tab')},()=>page.waitForFunction(()=>window.__calls.some(c=>/^update/i.test(c)),null,{timeout:20000,polling:20}));
    const lexeme=page.locator('[data-field-id="lexemeForm"] input,[data-field-id="lexemeForm"] [contenteditable="true"]').first();
    await step('rename the word',async()=>{await lexeme.click();await page.keyboard.type('x');await page.keyboard.press('Tab')},()=>page.waitForFunction(()=>window.__calls.some(c=>/^update/i.test(c)),null,{timeout:20000,polling:20}));
    const search=page.getByRole('textbox',{name:/filter|search/i}).first();
    await step('search mbo',async()=>{await search.click();await page.keyboard.type('mbo')},async()=>{await page.waitForFunction(()=>window.__calls.some(c=>/^searchEntries/i.test(c)),null,{timeout:20000,polling:20});await sleep(30);await settled()});
    r.memory=rss(); console.log(JSON.stringify(r));
  }catch(e){console.log('FAIL',app,e.message.slice(0,400)); if(browser) await browser.contexts()[0]?.pages()[0]?.screenshot({path:`${S}/out/fail-${app}.png`}).catch(()=>{})}
  finally{await browser?.close().catch(()=>{});srv.kill('SIGTERM');await Promise.race([new Promise(r=>srv.on('exit',r)),sleep(6000)]);if(srv.exitCode===null)srv.kill('SIGKILL');fs.closeSync(log);fs.rmSync(data,{recursive:true,force:true})}
}
