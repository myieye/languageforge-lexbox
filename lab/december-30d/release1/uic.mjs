import {createRequire} from 'node:module';
const {chromium}=createRequire('/home/user/wt/r1-old/frontend/viewer/package.json')('@playwright/test');
const port=process.argv[2];const b=await chromium.launch({executablePath:'/opt/pw-browsers/chromium'});const p=await b.newPage({viewport:{width:1200,height:760}});
const txt=async()=>(await p.locator('body').innerText()).replace(/\s*\n+\s*/g,' | ').slice(0,230);
await p.goto(`http://localhost:${port}/`,{timeout:90000});await p.getByText('lab',{exact:true}).first().click({timeout:60000});const t=Date.now();const s=()=>((Date.now()-t)/1000).toFixed(0)+'s';
await p.waitForTimeout(6000);await p.getByText('Close Dictionary').first().click();for(let i=0;i<4;i++){await p.waitForTimeout(2000);console.log(s(),'after Close Dictionary:',await txt())}
await p.getByText('ten',{exact:true}).first().click({timeout:30000}).catch(()=>console.log('no list'));for(let i=0;i<6;i++){await p.waitForTimeout(4000);console.log(s(),'other project:',(await p.locator('body').innerText()).match(/Filter[^\n]*|Still opening[^\n]*|Opening project[^\n]*/g))}
await p.reload();for(let i=0;i<5;i++){await p.waitForTimeout(4000);console.log(s(),'after a reload:',(await p.locator('body').innerText()).match(/Filter[^\n]*|Still opening[^\n]*|Opening project[^\n]*|loading[^\n]*/g))}
await b.close();
