import {go,step,wait,shot,toasts,S,all,word,diff,act,tabTo,lock,dlg} from './lib.mjs';
const P=5911,C='sena-3';let b=await all(P,'Harmony',C);const D=async l=>{const n=await all(P,'Harmony',C);console.log('  DB',l);for(const d of diff(b,n))console.log('     ',d);b=n};
const p=await go(P,'/project/'+C+'/browse');await p.locator('[role=table] [role=row]').first().waitFor({timeout:60000});await wait(1500);const k=p.keyboard;
const open=async w=>{await k.press('Control+f');await k.type(w,{delay:35});await k.press('ArrowDown');await tabTo2(w);await k.press('Enter');await wait(700)};
const tabTo2=async w=>{for(let i=0;i<300;i++){const a=await act(p);if(a.tag==='BUTTON'&&a.label.startsWith(w))return;await wait(20)}throw new Error('row')};

await open('gerego');await step(p,'a4 slow edit then next word',async()=>{const l=await lock('A',C,7);await tabTo(p,a=>a.f==='gloss');await k.press('End');await k.type(' SLOW');await open('kalene');await tabTo(p,a=>a.f==='gloss');await k.press('End');await k.type(' SLOW2');await open('khumi');await l.done;await wait(3000);return toasts(p)});await D('slow edits');
await step(p,'a4 fail edit then next word',async()=>{const l=await lock('A',C,45);await tabTo(p,a=>a.f==='gloss');await k.press('End');await k.type(' FAIL');await open('kalene');await tabTo(p,a=>a.f==='gloss');await k.press('End');await k.type(' FAIL2');await open('gerego');await l.done;await wait(6000);await shot(p,'a4_f1');const t=await toasts(p);await open('khumi');await tabTo(p,a=>a.f==='gloss');const x=await act(p);await wait(3000);await shot(p,'a4_f2');return [t,x,(await p.getByRole('alert').allInnerTexts()).slice(0,3)]});await D('failed edits');
await wait(20000);await D('failed edits 20s later');
await p.b.close();
