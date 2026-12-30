import {goP,go,wait,S,field,act,shot} from './lib.mjs';
const [,,mode,del,bef]=process.argv;const phone=mode==='phone';
const p=phone?await goP(5912,'/project/kula/browse','k'):await go(5912,'/project/kula/browse');await wait(5000);
const N=()=>field(p,'note').locator('[contenteditable=true]').first(),G=()=>field(p,'gloss').locator('input').first();
for(const w of ['mwana']){
const f=p.locator('input.real-input').first();if(!await f.isVisible()){await p.goto('http://localhost:5912/project/kula/browse');await wait(4000)}
await p.locator('input.real-input').first().fill(w);await wait(1200);await p.locator('[role=table] [role=row]').first().click();await wait(1500);
await p.evaluate(()=>{window.L=[];for(const t of ['focusin','focusout','beforeinput','input','keydown'])document.addEventListener(t,e=>L.push(t+':'+(e.target.closest?.('[data-field-id]')?.dataset.fieldId??e.target.tagName)+(e.data??e.key??'')+(e.defaultPrevented?'!':'')),true)});
await (phone?G().tap():G().click());await p.keyboard.press('End');await p.keyboard.type('x');const b=await N().innerText();await N().scrollIntoViewIfNeeded();{const bb=await N().boundingBox();const cdp=await p.c.newCDPSession(p);const pt=[{x:bb.x+bb.width/2,y:bb.y+bb.height/2}];await cdp.send('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:pt});await wait(+process.argv[5]);await cdp.send('Input.dispatchTouchEvent',{type:'touchEnd',touchPoints:[]});}await wait(+bef);console.log('sel',await p.evaluate(()=>{const s=getSelection();return [s.rangeCount,s.type,s.anchorNode?.nodeName,s.anchorNode?.parentElement?.closest('[data-field-id]')?.dataset.fieldId,s.anchorNode?.textContent?.slice(0,30)]}));await p.keyboard.type('abcdefgh',{delay:+del});const a=await N().innerText();await wait(300);
console.log(mode,w,del,bef,JSON.stringify(b),'->',JSON.stringify(a),JSON.stringify(await N().innerText()),(await act(p)).f,'\n   ',(await p.evaluate(()=>L)).slice(3).join(' ').slice(0,700));await shot(p,'k12');await field(p,'lexemeForm').locator('input').first().click();await wait(900)}
await p.b.close();
