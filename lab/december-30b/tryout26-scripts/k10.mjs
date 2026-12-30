import {goP,kb,step,wait,shot,toasts,S,all,diff,act,pid,restart,field,killBrowser} from './lib.mjs';
const P=5912,C='kula';let b=await all(P,'Harmony',C);const D=async l=>{const n=await all(P,'Harmony',C);console.log('  DB',l);for(const d of diff(b,n))console.log('     ',d.slice(0,300));b=n};
let p=await goP(P,'/project/kula/browse','k');await wait(6000);
const open=async w=>{const f=p.locator('input.real-input').first();if(!await f.isVisible().catch(()=>false)){await p.goto('http://localhost:5912/project/kula/browse');await wait(4000)}await p.locator('input.real-input').first().fill(w);await wait(1200);await p.locator('[role=table] [role=row]').first().tap();await wait(1300)};
const G=()=>field(p,'gloss').locator('input').first(),N=()=>field(p,'note').locator('[contenteditable=true]').first();

const w=process.argv[2],ms=+process.argv[3],txt=process.argv[4];

await step(p,'k10 '+process.argv.slice(2),async()=>{await open(w);const s=pid(P);if(process.argv[5])process.kill(s,'SIGSTOP');await G().tap();await p.keyboard.press('End');await p.keyboard.type(' '+txt);await N().tap();const a=await act(p);await p.keyboard.type(txt+' ');const n=await N().innerText();setTimeout(()=>process.kill(s,'SIGCONT'),4000);await wait(ms);await p.reload();const st=await p.evaluate(()=>Object.entries(sessionStorage).filter(([k])=>k.startsWith('unsaved')).map(([k,v])=>JSON.parse(v).length));await wait(6000);return [a,n,st,await N().innerText()]});
await D('k10');await p.b.close();
