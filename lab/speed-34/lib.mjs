import {createRequire} from 'node:module'; import {spawn} from 'node:child_process'; import fs from 'node:fs';
const {chromium}=createRequire('/root/wt/reader34/frontend/viewer/package.json')('playwright');
export const S='/tmp/run/r34'; export const sleep=ms=>new Promise(r=>setTimeout(r,ms));
export async function start(app,{fw=false,port=app==='dev'?18101:18102,data=`${S}/w-screen-${app}${fw?'-fw':''}`,fresh=true,bin=`app-${app}`,envName='Production',extra={}}={}){
  const src=`${S}/${app==='dev'?'base':'base-new'}`;
  if(fresh){fs.rmSync(data,{recursive:true,force:true}); fs.mkdirSync(data); if(!fw) fs.copyFileSync(`${src}/crdt.sqlite`,`${data}/crdt.sqlite`); else fs.cpSync(`${src}/fw`,`${data}/fw`,{recursive:true});}
  const env={...process.env,DOTNET_ROOT:'/root/.dotnet',TZ:'Europe/Vienna',ASPNETCORE_ENVIRONMENT:envName,ASPNETCORE_URLS:`http://localhost:${port}`,http_ports:String(port),LcmCrdt__ProjectPath:data,FwDataBridge__ProjectsFolder:data,FwDataBridge__TemplatesFolder:'/root/.nuget/packages/sil.lcmodel/11.0.0-beta0184/contentFiles/Templates',FwLiteWeb__BaseDataDir:data,
    FwLiteWeb__OpenBrowser:'false',Analytics__Enabled:'false',FwLiteWeb__EnableFileLogging:'false',FwLite__UpdateCheckCondition:'Never',BROWSER:'/bin/true',FwLite__OfferMergingInCrdtProjects:'true',...extra};
  const log=fs.openSync(`${S}/out/srv-${app}.log`,'w'); const srv=spawn('/root/.dotnet/dotnet',['FwLiteWeb.dll'],{cwd:`${S}/${bin}`,env,stdio:['pipe',log,log]});
  for(const t=Date.now();;){try{if((await fetch(`http://localhost:${port}/health`)).ok)break}catch{} if(Date.now()-t>90000)throw new Error('server');await sleep(50)}
  const browser=await chromium.launch({executablePath:'/opt/pw-browsers/chromium'}); const page=await (await browser.newContext({viewport:{width:1280,height:800},locale:'en-US'})).newPage();
  page.setDefaultTimeout(15000);
  const rss=(k='VmRSS')=>+new RegExp(k+':\\s+(\\d+)').exec(fs.readFileSync(`/proc/${srv.pid}/status`,'utf8'))[1]>>10;
  const cpu=()=>{const f=fs.readFileSync(`/proc/${srv.pid}/stat`,'utf8').split(') ')[1].split(' ');return (+f[11]+ +f[12])*10};
  const heap=()=>page.evaluate(()=>performance.memory?.usedJSHeapSize>>20);
  const stop=async()=>{await browser.close().catch(()=>{});srv.kill('SIGTERM');await Promise.race([new Promise(r=>srv.on('exit',r)),sleep(6000)]);if(srv.exitCode===null)srv.kill('SIGKILL');};
  return {page,browser,srv,port,rss,cpu,heap,stop,url:`http://localhost:${port}`,data};
}
