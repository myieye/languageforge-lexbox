import {start,shot,sleep,log,PORT,btns} from './lib.mjs';
const D=process.argv[2]; const U=`http://localhost:${PORT[D]}/api/mini-lcm/Harmony/example-project`;
const s=await start(D); const p=s.page;
await p.goto('/'); await sleep(2500); if(!(await p.getByRole('link',{name:/example/i}).count())){await p.getByRole('button',{name:'Create Example Project'}).click(); await sleep(7000);}
for(const e of await (await fetch(U+'/entries?count=1000')).json()) await fetch(`${U}/entry/${e.id}`,{method:'DELETE'});
const txt=async()=>(await p.locator('main').first().innerText()).replace(/\s*\n+\s*/g,' / ').slice(0,350);
for(const v of ['browse','add-words','reversal','duplicates','dashboard','tasks','activity','media']){await p.goto('/project/example-project/'+v); await sleep(2500); log(v,p.url().split('/').pop(),'|',await txt()); await shot(p,`em-${D}-${v}`)}
await p.goto('/project/example-project/browse'); await sleep(2000); await p.getByRole('button',{name:/New Word/}).first().click(); await sleep(800); await p.keyboard.type('Haus'); await shot(p,`em-${D}-new`); await btns(p.getByRole('dialog').last()); await p.getByRole('dialog').last().getByRole('button',{name:/Create|Add word|Save/i}).last().click(); await sleep(2000); await shot(p,`em-${D}-new2`); log('after new word',p.url().slice(-80),await txt());
await p.goto('/project/example-project/add-words'); await sleep(2000); await p.getByRole('textbox').first().click(); await p.keyboard.type('Baum'); await p.keyboard.press('Tab'); await p.keyboard.type('tree'); await p.keyboard.press('Enter'); await sleep(1500); await shot(p,`em-${D}-aw`);
log((await (await fetch(U+'/entries?count=1000')).json()).map(e=>JSON.stringify([e.lexemeForm,e.senses.map(x=>x.gloss),e.publishIn.length])));
await s.ctx.close();
