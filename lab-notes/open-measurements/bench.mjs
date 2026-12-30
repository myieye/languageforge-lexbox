// node bench.mjs <app> <crdt|fwdata> <project> <runs> [throttle=5] [sql] [desk] [mobile] ; one JSON line per run in out/
import {createRequire} from 'node:module';
import {spawn} from 'node:child_process';
import fs from 'node:fs';
const S=process.env.OPEN_BENCH_DIR;
const require=createRequire(''+process.env.REPO+'/frontend/viewer/package.json');
const {chromium}=require('playwright');
const [app,type,project,runsArg,...opts]=process.argv.slice(2);
const has=o=>opts.includes(o); const thr=Number(opts.find(o=>/^\d+$/.test(o))??5);
const dataApp=(opts.find(o=>o.startsWith('data='))??`data=${app.split('-')[0]}`).slice(5);
const tag=(opts.find(o=>o.startsWith('tag='))??'tag=').slice(4);
const port=17100+Math.floor(Math.random()*800);
const env={...process.env,PATH:S+'/bin:/root/.dotnet:'+process.env.PATH,DOTNET_ROOT:'/root/.dotnet',ASPNETCORE_ENVIRONMENT:'Production',ASPNETCORE_URLS:`http://localhost:${port}`,http_ports:String(port),
 LcmCrdt__ProjectPath:`${S}/data/${dataApp}`,FwDataBridge__ProjectsFolder:`${S}/data/fw-${project}`,FwLiteWeb__BaseDataDir:`${S}/data/${dataApp}`,
 FwLiteWeb__OpenBrowser:has('warmup')?'true':'false',Analytics__Enabled:'false',FwLiteWeb__EnableFileLogging:'false',FwLite__UpdateCheckCondition:'Never',BROWSER:'/bin/true'};
if(has('sql')) {env['Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command']='Information';env.Logging__LogLevel__LinqToDB='Information';}
if(has('trace')) env.Logging__LogLevel__Default='Debug';
const cpu=pid=>{try{const f=fs.readFileSync(`/proc/${pid}/stat`,'utf8').split(') ')[1].split(' ');return (Number(f[11])+Number(f[12]))*10}catch{return 0}};
const sleep=ms=>new Promise(r=>setTimeout(r,ms));
const init=()=>{
  const m=window.__m={calls:[],marks:{}};
  const js=x=>{try{return JSON.stringify(x??[]).slice(0,160)}catch{return ''}};
  const orig=console.debug.bind(console);
  console.debug=(...a)=>{ if(typeof a[0]==='string'&&a[0].startsWith('[Dotnet Proxy]')){const r=/\] (?:Calling )?(\w+) method (\w+)( returned)?/.exec(a[0]); if(r) m.calls.push([performance.now(),r[1]+'.'+r[2],r[3]?'ret':'call',r[3]?0:js(a[1])]);} };
  const words=()=>{const t=document.querySelector('[role="table"]'); if(!t) return false; for(const r of t.querySelectorAll('[role="row"]')) if(!r.querySelector('[data-skeleton]')&&r.textContent.trim()) return true; return false;};
  const field=()=>{const i=document.querySelector('[data-field-id="lexemeForm"] input, [data-field-id="lexemeForm"] [contenteditable="true"]'); return !!i&&!i.disabled&&!i.readOnly&&i.getClientRects().length>0};
  const home=()=>!!document.querySelector('a[href^="/project/"],a[href^="/fwdata/"]');
  const checks={home,words,field}; m.watch=n=>{m.marks[n]=undefined; m.waiting.add(n)}; m.waiting=new Set(['home']);
  const tick=()=>{for(const n of [...m.waiting]) if(checks[n]()){m.waiting.delete(n); m.marks[n]=performance.now();} };
  const start=()=>{new MutationObserver(tick).observe(document.documentElement,{childList:true,subtree:true,characterData:true,attributes:true,attributeFilter:['class','disabled','readonly','style']});tick()};
  if(document.documentElement) start(); else document.addEventListener('readystatechange',start,{once:true});
  addEventListener('click',()=>{m.marks.click=performance.now()},true);
};
fs.mkdirSync(S+'/out',{recursive:true});
const out=fs.createWriteStream(`${S}/out/${app}-${type}-${project}${tag}.jsonl`,{flags:'a'});
for(let run=0;run<Number(runsArg);run++){
  const log=fs.openSync(`${S}/out/server-${app}-${type}-${project}${tag}.log`,'w');
  const t0=Date.now();
  const srv=spawn('/root/.dotnet/dotnet',['FwLiteWeb.dll'],{cwd:`${S}/app-${app}`,env,stdio:['pipe',log,log]});
  const logPos=()=>fs.fstatSync(log).size;
  let browser;
  try{
    while(true){ try{ if((await fetch(`http://localhost:${port}/health`)).ok) break }catch{} if(Date.now()-t0>90000||srv.exitCode!==null) throw new Error('server'); await sleep(50);}
    const r={app,type,project,run,at:new Date().toISOString(),load:fs.readFileSync('/proc/loadavg','utf8').split(' ')[0],health:Date.now()-t0,srvCpuStart:cpu(srv.pid)};
    if(has('warmup')) await sleep(8000);
    browser=await chromium.launch({executablePath:'/opt/pw-browsers/chromium',headless:true});
    const ctx=await browser.newContext({viewport:has('mobile')?{width:390,height:844}:{width:1280,height:800},locale:'en-US'});
    const page=await ctx.newPage(); page.on('pageerror',e=>console.error('PAGEERR',e.message));
    const cdp=await ctx.newCDPSession(page); await cdp.send('Network.enable'); let rx=0,tx=0,frames=0,http=0,reqs=0;
    cdp.on('Network.webSocketFrameReceived',e=>{rx+=e.response.payloadData.length;frames++}); cdp.on('Network.webSocketFrameSent',e=>{tx+=e.response.payloadData.length});
    cdp.on('Network.loadingFinished',e=>{http+=e.encodedDataLength;reqs++});
    await cdp.send('Performance.enable',{timeDomain:'threadTicks'}); await cdp.send('Emulation.setCPUThrottlingRate',{rate:thr});
    if(has('prof')){await cdp.send('Profiler.enable');await cdp.send('Profiler.setSamplingInterval',{interval:500});}
    await page.addInitScript(init);
    const met=async()=>{const m=Object.fromEntries((await cdp.send('Performance.getMetrics')).metrics.map(x=>[x.name,x.value]));return {task:m.TaskDuration*1000,script:m.ScriptDuration*1000,layout:(m.LayoutDuration+m.RecalcStyleDuration)*1000}};
    const snap=async()=>({srv:cpu(srv.pid),rx,tx,frames,http,reqs,...(await met())});
    const diff=(a,b)=>Object.fromEntries(Object.keys(a).map(k=>[k,Math.round(b[k]-a[k])]));
    const mark=n=>page.waitForFunction(n=>window.__m.marks[n]!==undefined,n,{timeout:180000,polling:100}).then(()=>page.evaluate(n=>window.__m.marks[n],n));
    const s0=await snap(); const tn=Date.now(); await page.goto(`http://localhost:${port}/`); r.home=Math.round(await mark('home')); await sleep(2500); const s1=await snap();
    r.homeCost=diff(s0,s1); r.homeCalls=await page.evaluate(()=>{const c=window.__m.calls;window.__m.calls=[];return c});
    const href=type==='crdt'?`/project/${project}`:`/fwdata/${project}`;
    for(const phase of ['cold','warm']){
      const link=page.locator(`a[href^="${href}"]`).first();
      if(has('prof')) await cdp.send('Profiler.start');
      const a=await snap(); const lp=logPos(); await page.evaluate(()=>{const m=window.__m;m.calls=[];m.watch('words');m.watch('field')}); await link.click();
      const w=await mark('words'), c=await page.evaluate(()=>window.__m.marks.click); const entryAt=()=>page.evaluate(()=>window.__m.marks.field===undefined?null:window.__m.marks.field-window.__m.marks.click); const wordsCost=diff(a,await snap()); await sleep(4000);
      const restored=await entryAt(); const b=await snap(); const lp2=logPos();
      if(has('prof')) {const p=await cdp.send('Profiler.stop');fs.writeFileSync(`${S}/out/${app}-${type}-${project}${tag}-${phase}.cpuprofile`,JSON.stringify(p.profile));}
      if(has('shot')) await page.screenshot({path:`${S}/out/${app}-${type}-${project}-${phase}.png`});
      const calls=await page.evaluate(()=>{const x=window.__m.calls;window.__m.calls=[];return x});
      await page.evaluate(()=>window.__m.watch('field')); if(has('prof')) await cdp.send('Profiler.start');
      await page.locator('[role="table"] [role="row"]').nth(3).click();
      const f=await mark('field'), c2=await page.evaluate(()=>window.__m.marks.click); if(has('prof')) {const p=await cdp.send('Profiler.stop');fs.writeFileSync(`${S}/out/${app}-${type}-${project}${tag}-${phase}-entry.cpuprofile`,JSON.stringify(p.profile));} await sleep(2500); const d=await snap(); const lp3=logPos();
      if(has('shot')) await page.screenshot({path:`${S}/out/${app}-${type}-${project}-${phase}-entry.png`});
      const wc=await page.evaluate(()=>{const x=window.__m.calls;window.__m.calls=[];return x});
      r[phase]={words:Math.round(w-c),restored:restored===null?null:Math.round(restored),wordsCost,settled:diff(a,b),nCalls:calls.filter(x=>x[2]==='call').length,callsBeforeWords:calls.filter(x=>x[2]==='call'&&x[0]<=w).length,calls:calls.map(x=>[Math.round(x[0]-c),...x.slice(1)]),open:Math.round(f-c2),openCost:diff(b,d),openCalls:wc.map(x=>[Math.round(x[0]-c2),...x.slice(1)]),log:[lp,lp2,lp3]};
      if(phase==='cold'){ await page.evaluate(()=>window.lexbox.SvelteNavigate('/')); await page.locator(`a[href^="${href}"]`).first().waitFor({timeout:60000}); await sleep(3000);}
    }
    out.write(JSON.stringify(r)+'\n');
    const f=p=>`words ${p.words} (srv ${p.wordsCost.srv} task ${p.wordsCost.task}) settled srv ${p.settled.srv} task ${p.settled.task} calls ${p.nCalls} rx ${p.settled.rx>>10}k; open ${p.open} srv ${p.openCost.srv} task ${p.openCost.task}`;
    console.log(`${app} ${type} ${project} #${run} load ${r.load} health ${r.health} cpu ${r.srvCpuStart} home ${r.home} | cold ${f(r.cold)} | warm ${f(r.warm)}`);
  }catch(e){console.log('FAIL',app,project,e.message.slice(0,300))}
  finally{ await browser?.close().catch(()=>{}); srv.kill('SIGTERM'); await Promise.race([new Promise(r=>srv.on('exit',r)),sleep(8000)]); if(srv.exitCode===null)srv.kill('SIGKILL'); fs.closeSync(log);}
}
out.end();
