import {createRequire} from 'node:module'; import {spawn} from 'node:child_process'; import fs from 'node:fs';
const {chromium}=createRequire('/root/wt/reader34/frontend/viewer/package.json')('playwright');
export const sleep=ms=>new Promise(r=>setTimeout(r,ms)); const M='/tmp/run/mem', R='/tmp/run/r34';
export async function start({bin,base,port,env:extra={},browser:wantBrowser=true,quietConsole=false,ctx={}}){
  const data=`${M}/w-${port}`; fs.rmSync(data,{recursive:true,force:true}); fs.mkdirSync(data); fs.copyFileSync(`${R}/${base}/crdt.sqlite`,`${data}/crdt.sqlite`);
  if(process.env.FW) fs.cpSync(`${R}/${base}/fw`,`${data}/fw`,{recursive:true});
  const env={...process.env,DOTNET_ROOT:'/root/.dotnet',TZ:'Europe/Vienna',ASPNETCORE_ENVIRONMENT:'Production',ASPNETCORE_URLS:`http://localhost:${port}`,http_ports:String(port),LcmCrdt__ProjectPath:data,FwDataBridge__ProjectsFolder:data,FwDataBridge__TemplatesFolder:'/root/.nuget/packages/sil.lcmodel/11.0.0-beta0184/contentFiles/Templates',FwLiteWeb__BaseDataDir:data,
    FwLiteWeb__OpenBrowser:'false',Analytics__Enabled:'false',FwLiteWeb__EnableFileLogging:'false',FwLite__UpdateCheckCondition:'Never',BROWSER:'/bin/true',FwLite__OfferMergingInCrdtProjects:'true',...extra};
  const log=fs.openSync(`${M}/out/srv-${port}.log`,'w'); const srv=spawn('/root/.dotnet/dotnet',['FwLiteWeb.dll'],{cwd:bin.startsWith('/')?bin:`${R}/${bin}`,env,stdio:['pipe',log,log]});
  for(const t=Date.now();;){try{if((await fetch(`http://localhost:${port}/health`)).ok)break}catch{} if(Date.now()-t>90000)throw new Error('server');await sleep(50)}
  const stat=k=>+(new RegExp(k+':\\s+(\\d+)').exec(fs.readFileSync(`/proc/${srv.pid}/status`,'utf8'))?.[1]??0)>>10;
  const r={srv,port,data,url:`http://localhost:${port}`,rss:()=>stat('VmRSS'),anon:()=>stat('RssAnon'),file:()=>stat('RssFile')};
  if(wantBrowser){ r.browser=await chromium.launch({executablePath:'/opt/pw-browsers/chromium',args:['--js-flags=--expose-gc','--use-fake-device-for-media-stream','--use-fake-ui-for-media-stream']}); r.context=await r.browser.newContext({viewport:{width:1280,height:800},locale:'en-US',...ctx}); r.page=await r.context.newPage(); r.page.setDefaultTimeout(15000);
    if(process.env.VIEW){const T={js:'text/javascript',css:'text/css',woff2:'font/woff2',svg:'image/svg+xml',json:'application/json',wasm:'application/wasm'};await r.context.route('**/_content/FwLiteShared/viewer/**',(rt)=>{const f=process.env.VIEW+decodeURIComponent(new URL(rt.request().url()).pathname).split('/viewer')[1].replace(/\.[a-z0-9]{10}(\.\w+)$/,'$1');if(!fs.existsSync(f)){console.log('missing',f);return rt.continue()}return rt.fulfill({body:fs.readFileSync(f),contentType:T[f.split('.').pop()]??'application/octet-stream'})})}
    if(quietConsole) await r.page.addInitScript(()=>{console.debug=()=>{};});
    r.cdp=await r.context.newCDPSession(r.page); await r.cdp.send('Performance.enable'); await r.cdp.send('HeapProfiler.enable');
    r.gc=async()=>{for(let i=0;i<4;i++){await r.cdp.send('HeapProfiler.collectGarbage');await sleep(150);}};
    r.metrics=async()=>{await r.gc();const m=Object.fromEntries((await r.cdp.send('Performance.getMetrics')).metrics.map(x=>[x.name,x.value]));return {heap:+(m.JSHeapUsedSize/1048576).toFixed(1),nodes:m.Nodes,lis:m.JSEventListeners,docs:m.Documents,attached:await r.page.evaluate(()=>document.querySelectorAll('*').length),rss:r.rss()}};
    r.snap=async(name)=>{const f=fs.createWriteStream(`${M}/out/${name}.heapsnapshot`);const h=({chunk})=>f.write(chunk);r.cdp.on('HeapProfiler.addHeapSnapshotChunk',h);await r.gc();await r.cdp.send('HeapProfiler.takeHeapSnapshot',{reportProgress:false});r.cdp.off('HeapProfiler.addHeapSnapshotChunk',h);await new Promise(d=>f.end(d));};
  }
  r.stop=async()=>{await r.browser?.close().catch(()=>{});srv.kill('SIGTERM');await Promise.race([new Promise(d=>srv.on('exit',d)),sleep(6000)]);if(srv.exitCode===null)srv.kill('SIGKILL');fs.rmSync(data,{recursive:true,force:true});};
  return r;
}
