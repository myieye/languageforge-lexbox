// Somebody else clears or replaces a text exactly between what the page last read and its save. Every way to leave the field, three fields.
// node cleared-after-leaving.orders.mjs FwData|Harmony [port]    Nothing may be SILENT.
import {App, wait} from './app.mjs';
import {Robot} from './robot.mjs';

const kind=process.argv[2], port=+(process.argv[3] ?? 5931), dir='/tmp/robot-user', app=new App(port,dir+'/app-'+port,kind); await app.start({fresh:true}); let k=0;
for (const [field,ws] of [['note','en'],['lexemeForm','seh'],['gloss','en']]) for (const way of ['blur','next','other page','blur, then page']) for (const how of ['clear','replace']) {
  const r=new Robot(app,dir+'/template','c'+ ++k+'y',{}); await r.start(); r.note=()=>{};
  const e=(await r.app.api(r.code,'GET','entries?count=100')).find(e=>e.note?.en&&e.senses[0]?.gloss.en); const id=field==='gloss'?e.senses[0].id:e.id, key=`${id}/${field}/${ws}`;
  await r.goto(`${app.base}/${r.code}/browse?entryId=${e.id}&entryOpen=true`); await r.p.waitForFunction(id=>[...document.querySelectorAll('details code')].some(c=>c.textContent.includes(id)),e.id); await wait(400);
  await r.type([0,0.6,0,0],(f)=>`${f.id}/${f.field}/${f.ws}`===key);
  const go=r.hold('holdOut'); const from=r.said.length;
  if(way.startsWith('blur')) await r.p.evaluate(()=>document.activeElement.blur()); else if(way==='next') await r.click(r.p.getByRole('button',{name:'Next word'})); else await r.menu(/^\s*Dashboard/);
  await r.saveIsHeld(); await r.writeThere(key,how); go(); await wait(700);
  if(way==='blur, then page') { await r.menu(/^\s*Dashboard/); }
  await wait(1500);
  const said=r.said.slice(from).replace(/\s+/g,' '), msg=[...new Set(said.match(/was cleared somewhere else|This was cleared somewhere else|replaced something that was changed|Your text replaces/g)??[])];
  const text=await r.p.evaluate(()=>[...document.querySelectorAll('[data-sonner-toast]')].map(e=>e.innerText.replace(/\s+/g,' ')).join('|'));
  console.log(msg.length?'said  ':'SILENT',kind,field,way,how,'|',msg.join(' + '),'|',text.slice(0,130), '| now',(await r.placeOf(key)).text.slice(0,30));
  if(k===3||k===5) await r.p.screenshot({path:`/tmp/robot-user/clear-${kind}-${k}.png`});
  await r.browser.close();
}
await app.kill();
