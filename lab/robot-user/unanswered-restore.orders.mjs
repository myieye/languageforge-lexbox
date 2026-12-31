// Restore is pressed, and the app dies before it hears of it, while it waits for the database, or before it answers.
// node unanswered-restore.orders.mjs [frozen] [locked] [unanswered]    Afterwards the word has to be back, or the page has to say that it was deleted.
import {App, wait} from './app.mjs';
import {Robot} from './robot.mjs';

const dir='/tmp/robot-user', app=new App(5931,dir+'/app-5931'); await app.start({fresh:true});
const ID='15d79015-b0da-4b06-ba7d-255ed156e7fb';
let k=0;
for (const order of process.argv.length > 2 ? process.argv.slice(2) : ['frozen', 'locked', 'unanswered']) for (const width of [1280,390]) {
  const r=new Robot(app,dir+'/template','x'+ ++k+'y',{}); await r.start(); r.note=(...a)=>r.log.push(a.join(' '));
  await r.p.setViewportSize({width,height:800});
  await r.goto(`/project/${r.code}/browse?entryId=${ID}&entryOpen=true`); await wait(800);
  await r.p.getByRole('button',{name:'More options'}).last().click(); await wait(300);
  await r.p.getByText(/Delete (word|entry)/).last().click(); await wait(300);
  await r.p.getByRole('alertdialog').or(r.p.getByRole('dialog')).last().getByRole('button',{name:/Delete/}).last().click();
  const b=r.p.getByRole('button',{name:/^\W*Restore/}); await b.waitFor(); await wait(600);
  let open;
  if (order==='frozen') app.freeze();
  if (order==='locked') open=await app.lock(r.code);
  if (order==='unanswered') r.p.robot.holdIn=[];
  await b.click(); await wait(700);
  const mid=await r.p.locator('main').last().innerText();
  await app.kill(); await wait(300); r.p.robot.holdIn=undefined; if(open) await open(); await wait(1000); await app.start();
  const times=[]; for(let i=0;i<16;i++){await wait(500); const s=await r.p.evaluate(()=>document.querySelector('details code')?'shown':/was deleted/.test(document.body.innerText)?'was deleted':'nothing').catch(()=>'loading'); if(times.at(-1)?.[1]!==s) times.push([i*0.5,s,r.p.url().split('/').pop()]);}
  const stored=(await app.api(r.code,'GET','entries?count=1000')).some(e=>e.id===ID);
  console.log(order,width,'stored:',stored,JSON.stringify(times),'| toasts:',r.said.replace(/\s+/g,' ').slice(-150));
  await r.p.screenshot({path:`/tmp/robot-user/${order}-${width}.png`}); await r.browser.close();
}
await app.kill();
