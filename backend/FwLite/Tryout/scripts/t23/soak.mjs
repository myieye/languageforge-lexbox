// both devices type in their own fields of the same words, syncs arrive any time, backends get killed; FieldWorks syncs now and then
import {open,start,sleep,log,words,exchange,fld,cli,T} from './lib.mjs'; import {execSync,spawn} from 'child_process';
const secs=+(process.argv[2]??240), kills=process.argv[3]!=='nokill'; const R=n=>Math.floor(Math.random()*n);
const b=await start('B',null??undefined,{timeout:40000}), a=await start('A',undefined,{timeout:40000}); await exchange('A','B','A');
const names=['mawu4-2','mawu4-3','mawu4-4','mawu4-5']; const ids={}; for(const w of names) ids[w]=(await words('B')).find(e=>e.lexemeForm.seh===w).id;
const own={A:['gloss','note'],B:['definition','citationForm']}; const typed={}; let stop=false,n=0,busy={A:false,B:false};
const T0=Date.now(), tr={A:[],B:[]}, ev=(d,...x)=>tr[d].push([Date.now()-T0,...x]); for(const [x,d] of [[a,'A'],[b,'B']]) {x.page.on('load',()=>ev(d,'LOAD')); x.page.on('framenavigated',()=>ev(d,'nav',x.page.url().slice(-50,-15)));}
async function person(d,p){ let cur; while(!stop){ try{
  if(!cur||R(3)===0){cur=names[R(names.length)]; await p.evaluate(u=>{history.pushState({},'',u);window.dispatchEvent(new PopStateEvent('popstate'))},`/project/lab/browse?entryId=${ids[cur]}&entryOpen=true`); await p.locator('header h2').first().waitFor(); await sleep(400+R(900)); 
    const shown=new URL(p.url()).searchParams.get('entryId'); if(shown!==ids[cur])continue;}
  const f=own[d][R(2)]; const l=fld(p,f); const v=`${d}${++n}-${f.slice(0,3)}`; await l.click({timeout:9000}); ev(d,'click',ids[cur].slice(0,4),f,v); await p.keyboard.press('ControlOrMeta+a'); await p.keyboard.type(v,{delay:R(60)}); 
  const url=new URL(p.url()).searchParams.get('entryId'); const val=await l.evaluate(e=>e.value??e.innerText).catch(()=>'?'); if(val.trim()!==v){log('  !! while typing',d,cur,f,'typed',v,'shows',val);} 
  ev(d,'typed',v,'shows',val); const act=R(4); if(act<2)await p.keyboard.press('Tab'); else if(act===2) await p.getByRole('button',{name:/Next word|Previous word/}).nth(R(2)).click({timeout:4000}).then(()=>{cur=undefined}).catch(()=>{}); else await l.blur();
  ev(d,'left',v,act); if(url===ids[cur]||!cur) typed[`${url}|${f}`]=v; else log('page moved',d);
  await sleep(R(500)); }catch(e){if(!stop)log('  err',d,e.message.split('\n')[0].slice(0,120)); cur=undefined; await sleep(1500);} } }
async function syncs(){ while(!stop){ const d='AB'[R(2)]; if(!busy[d]) await exchange(d).catch(()=>{}); await sleep(R(900)); } }
async function killer(){ while(!stop){ await sleep(7000+R(9000)); if(stop||!kills)continue; const d='AB'[R(2)]; busy[d]=true; execSync(`${T}/down.sh ${d} || true`); ev(d,'KILLED'); await sleep(R(2500)); await new Promise(r=>spawn(`${T}/up.sh`,[d]).on('close',r)); ev(d,'UP'); busy[d]=false; } }
for(const [x,d] of [[a,'A'],[b,'B']]) await open(x.page,ids[names[0]]);
const L=console.log; console.log=(...x)=>/exchange/.test(x[0])?0:L(...x);
const all=[person('A',a.page),person('B',b.page),syncs(),killer()]; await sleep(secs*1000); stop=true; await Promise.all(all); console.log=L; await sleep(6000);
await exchange('A','B','A','B'); const fs=await import('fs'); fs.writeFileSync(T+'/trace.json',JSON.stringify(tr)); const get=(e,f)=>{const v=f==='gloss'?e.senses[0].gloss:f==='definition'?e.senses[0].definition:e[f]; const x=Object.entries(v??{}).filter(([k])=>!k.includes('audio')).map(([,y])=>typeof y==='string'?y:y.spans.map(s=>s.text).join('')); return x[0]};
let bad=0; const [wa,wb]=[await words('A'),await words('B')]; for(const [k,v] of Object.entries(typed)){const [id,f]=k.split('|'); const [x,y]=[get(wa.find(e=>e.id===id),f),get(wb.find(e=>e.id===id),f)]; if(x!==v||y!==v){bad++;log('<<<<',id.slice(0,4),f,'typed last',v,'A has',x,'B has',y); const l=tr[v[0]], i=l.findIndex(q=>q.includes(v)); L(l.slice(Math.max(0,i-9),i+12).map(q=>q.join(' ')).join('\n'))}}
log(`${n} texts typed, ${Object.keys(typed).length} fields, ${bad} wrong`); log('toasts',await a.page.locator('[data-sonner-toast]').allInnerTexts(),await b.page.locator('[data-sonner-toast]').allInnerTexts());
cli('sync'); await exchange('A','B'); cli('check'); cli('replay','A'); cli('replay','B'); await b.ctx.close(); await a.ctx.close();
