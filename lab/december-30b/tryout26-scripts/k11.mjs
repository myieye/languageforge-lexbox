import {goP,go,wait,S,field,act} from './lib.mjs';
const phone=process.argv[2]==='phone';
const p=phone?await goP(5912,'/project/kula/browse','k'):await go(5912,'/project/kula/browse');await wait(5000);
const f=p.locator('input.real-input').first();await f.fill('nyama');await wait(1200);await p.locator('[role=table] [role=row]').first().click();await wait(1500);
const G=()=>field(p,'gloss').locator('input').first(),N=()=>field(p,'note').locator('[contenteditable=true]').first(),D=()=>field(p,'definition').locator('[contenteditable=true]').first();
for(const [edit,delay,before,T] of [[0,0,0,N],[1,0,0,N],[1,60,0,N],[1,60,150,N],[1,60,400,N],[1,60,0,D],[1,60,300,D]]){
 await N().scrollIntoViewIfNeeded();if(edit){await G().click();await p.keyboard.press('End');await p.keyboard.type('x')}
 const b=await T().innerText();if(phone)await T().tap();else await T().click();await wait(before);await p.keyboard.type('abcdefgh',{delay});await wait(50);const a=await T().innerText();console.log(phone?'phone':'desk',{edit,delay,before,f:T===N?'note':'def'},JSON.stringify(b),'->',JSON.stringify(a),(await act(p)).f);
 await field(p,'lexemeForm').locator('input').first().click();await wait(1200);console.log('     later',JSON.stringify(await T().innerText()))}
await p.b.close();
