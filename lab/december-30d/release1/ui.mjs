// node ui.mjs <port> <shot prefix> <path...>: opens the home page, then the project, tells what is on the screen
import {createRequire} from 'node:module';
const {chromium}=createRequire('/home/user/wt/r1-old/frontend/viewer/package.json')('@playwright/test');
const [port,pre,name='lab']=process.argv.slice(2);const b=await chromium.launch({executablePath:'/opt/pw-browsers/chromium'});const p=await b.newPage({viewport:{width:1200,height:760}});
p.on('pageerror',e=>console.log('PAGEERR',e.message.slice(0,200)));
const txt=async()=>(await p.locator('body').innerText()).replace(/\s*\n+\s*/g,' | ').slice(0,900);
await p.goto(`http://localhost:${port}/`,{timeout:90000});await p.getByText(/Local|Projects|Dictionar/i).first().waitFor({timeout:90000}).catch(e=>console.log('no home'));await p.waitForTimeout(5000);console.log('HOME',await txt());await p.screenshot({path:pre+'-home.png'});
const row=p.getByText(name,{exact:true}).first();const t=Date.now();await row.click({timeout:8000}).catch(e=>console.log('no row'));
for(const s of [1,3,6,15]){await p.waitForTimeout(s*1000);console.log(((Date.now()-t)/1000).toFixed(0)+'s',(await txt()).slice(0,500))}
await p.screenshot({path:pre+'-open.png'});await p.goto(`http://localhost:${port}/`);await p.waitForTimeout(4000);console.log('HOME AGAIN',(await txt()).slice(0,300));await b.close();
