// node msoak.mjs <world> <seed> <rounds> <ops per round>: recordings and pictures at random on two devices and in FieldWorks, one device now and then without uploads
import {go,wait,S,dlg} from './lib.mjs';import fs from 'fs';import {execSync} from 'child_process';
const [world,seed,rounds,ops]=process.argv.slice(2);let s=+seed;const r=()=>{s=(s*1103515245+12345)&0x7fffffff;return s/0x7fffffff},ri=n=>Math.floor(r()*n),pick=a=>a[ri(a.length)];
const W=`${S}/T/worlds/${world}`;const sh=c=>{try{return execSync(c,{encoding:'utf8',cwd:S,maxBuffer:1e8,shell:'/bin/bash',stdio:['pipe','pipe','pipe']})}catch(e){return 'ERR '+(e.stdout+e.stderr).slice(0,1500)}};
const L=(...a)=>{const x=a.join(' ');fs.appendFileSync(`${S}/logs/msoak-${seed}.txt`,x+'\n');console.log(x)};fs.writeFileSync(`${S}/logs/msoak-${seed}.txt`,'');
const words=['kisu','jiwe','mti','mbuzi','nyumba','moto'];let n=0;fs.mkdirSync(S+'/T/media/gen',{recursive:true});
const img=()=>{const f=`${S}/T/media/gen/${pick(['IMG_1','photo','picha é'])}.png`;sh(`python3 -c "from PIL import Image;im=Image.new('RGB',(40+${++n},60),(${ri(255)},${ri(255)},${ri(255)}));im.save('${f}')"`);return f};
const P=[await go(5970,'/project/lab/browse'),await go(5971,'/project/lab/browse',{phone:true})];P.forEach((p,i)=>{p.n='AB'[i];p.port=5970+i});
const ents=async p=>(await fetch(`http://localhost:${p.port}/api/mini-lcm/Harmony/lab/entries?count=1000`)).json();const flat=v=>typeof v==='string'?v:(v?.spans??[]).map(s=>s.text).join('');
const open=async(p,w)=>{const e=(await ents(p)).find(e=>flat(e.lexemeForm?.seh)===w);if(!e)return false;await p.goto(`http://localhost:${p.port}/project/lab/browse?entryId=${e.id}&entryOpen=true`);await p.locator('[data-field-id="lexemeForm"]').first().waitFor({timeout:20000});await wait(500);return true};
const item=async(p,t)=>{await wait(350);const m=p.getByRole('menuitem',{name:t});if(await m.count())await m.first().click();else await dlg(p).getByRole('button',{name:t}).first().click();await wait(500)};
const file=async(p,b,f)=>{const [fc]=await Promise.all([p.waitForEvent('filechooser'),b.click()]);await fc.setFiles(f);await wait(700)};
const rec=async p=>{const d=dlg(p);await d.getByRole('button',{name:'Start recording'}).click();await wait(300+ri(900));await d.getByRole('button',{name:/stop/i}).click();await wait(900);await dlg(p).getByRole('button',{name:/^Save/}).click();await wait(900)};
const pa=async p=>{const b=p.locator('[data-field-id=pictures]').getByRole('button',{name:'Picture actions'});const c=await b.count();if(!c)return false;await b.nth(ri(c)).click();return true};
const act={
 async record(p){const b=p.getByRole('button',{name:/^Add audio/});const c=await b.count();if(!c)return 'none';await b.nth(ri(c)).click();await wait(500);await rec(p)},
 async rerec(p){const b=p.getByRole('button',{name:/^Audio options/});const c=await b.count();if(!c)return 'none';await b.nth(ri(c)).click();await item(p,/Replace audio/);await rec(p)},
 async remaud(p){const b=p.getByRole('button',{name:/^Audio options/});const c=await b.count();if(!c)return 'none';await b.nth(ri(c)).click();await item(p,/Remove audio/)},
 async addpic(p){const b=p.getByRole('button',{name:'Add picture'});await file(p,b.nth(ri(await b.count())),img());const d=dlg(p);await d.getByRole('textbox').first().click();await p.keyboard.type('cap'+(++n)+'q');await d.getByRole('button',{name:'Add picture'}).last().click();await wait(900);return 'cap'+n+'q'},
 async reppic(p){if(!await pa(p))return 'none';await item(p,/Edit/);await file(p,dlg(p).getByRole('button',{name:'Replace picture'}),img());await dlg(p).getByRole('button',{name:'Save'}).last().click();await wait(900)},
 async cappic(p){if(!await pa(p))return 'none';await item(p,/Edit/);await dlg(p).getByRole('textbox').nth(ri(3)).click();await p.keyboard.type('c'+(++n)+'q');await dlg(p).getByRole('button',{name:'Save'}).last().click();await wait(700);return 'c'+n+'q'},
 async delpic(p){if(!await pa(p))return 'none';await item(p,/Delete/);await p.getByRole('alertdialog').or(p.getByRole('dialog')).last().getByRole('button',{name:/Delete/}).last().click();await wait(700)},
};
const ex=p=>sh(`curl -s -X POST "http://localhost:${p.port}/api/test/lab/lab-http?url=http://127.0.0.1:5978"`).slice(0,200);
for(let k=0;k<+rounds;k++){
 const off=ri(3);for(const x of 'AB')fs.rmSync(S+'/offline-'+x,{force:true});if(off<2)fs.writeFileSync(S+'/offline-'+'AB'[off],'');L(`== round ${k}, no uploads: ${['A','B','-'][off]}`);
 for(let i=0;i<+ops;i++){const p=pick(P),w=r()<.6?words[k%words.length]:pick(words),a=pick(Object.keys(act).concat('addpic','record'));try{if(!await open(p,w)){L(p.n,'no',w);continue}L(p.n,a,w,await act[a](p)??'')}catch(e){L('  ERR',p.n,a,w,e.message.split('\n').slice(0,2).join('|').slice(0,160))}if(r()<.3)L('ex',p.n,ex(p))}
 const fw=[];for(let i=ri(4);i>0;i--){const w=pick(words);fw.push(pick([`addpic|${w}|${img()}|fwcap${++n}q|0`,`cappic|${w}|fwc${++n}q|0`,`delpic|${w}|0`,`repic|${w}|${img()}|0`,`audio|${w}|${S}/T/media/tone2.wav|fw${++n}q.wav|${pick(['lex','cit'])}`,`audio|${w}|||lex`]))}
 for(const f of fw){fs.writeFileSync(S+'/fwop',f+'\n');sh(`./fw.sh ${world} < fwop`);L('fw',f.replace(S,''))}
 for(const p of [P[0],P[1],P[0]])ex(p);const o=sh(`./hs.sh ${world}`);L(o.split('\n').filter(l=>/^sync|bad|NO FILE|DANG|xcept/.test(l)).join(' ; '));for(const p of P)ex(p);
 if(k%2||k==rounds-1){for(const x of 'AB')fs.rmSync(S+'/offline-'+x,{force:true});for(const p of [...P,...P])ex(p);L(sh(`./hs.sh ${world}`).split('\n').filter(l=>/^sync|bad|NO FILE/.test(l)).join(' ; '));for(const p of P)ex(p);
  L(sh(`./check.sh ${world}`).split('\n').filter(l=>!/ORDER|^$/.test(l)).join('\n'));L(sh(`python3 media.py ${world}`).split('\n').filter(l=>/BAD|Trace|Error/.test(l)).map(x=>x.slice(0,300)).join('\n')||'media ok');}
}
for(const p of P)await p.b.close();process.exit(0);
