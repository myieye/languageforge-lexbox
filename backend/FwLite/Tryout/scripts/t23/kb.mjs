import {start,shot,sleep,log,find,brief,words} from './lib.mjs';
const b=await start('B'); const p=b.page; const k=async(...ks)=>{for(const x of ks){await p.keyboard.press(x);await sleep(120)}};
const f=()=>p.evaluate(()=>{const e=document.activeElement;if(!e||e===document.body)return 'BODY';const fe=e.closest('[data-field-id]');return `${e.tagName.toLowerCase()} ${(e.getAttribute('aria-label')||e.title||e.getAttribute('placeholder')||e.innerText||'').replace(/\s+/g,' ').slice(0,40)}${fe?' ['+fe.dataset.fieldId.slice(0,14)+']':''} v=${(e.value??'').slice(0,20)}`});
const tabs=async(n,key='Tab')=>{const o=[];for(let i=0;i<n;i++){await k(key);o.push(await f())}log('  '+o.join(' > '))};
await p.goto('/project/lab/browse'); await sleep(3000); log('start',await f()); 
await p.getByRole('textbox').first().focus(); await p.keyboard.type('mbuzi'); await sleep(1200); await tabs(7); await shot(p,'kb-0');
await p.getByRole('textbox').first().focus(); await k('ArrowDown'); log('arrow down from the search:',await f()); await k('Enter'); await sleep(1000); log('enter:',await f(),p.url().slice(-60));
// open the word via keyboard on the row
for(let i=0;i<14&&!/button mbuzi/.test(await f());i++) await k('Tab'); log('row?',await f()); await k('Enter'); await sleep(1200); log('opened, focus',await f()); await tabs(12);
await p.locator('[data-field-id="gloss"] input').first().focus(); await k('End'); await p.keyboard.type(' kb'); await tabs(6); await sleep(500); log('saved',brief((await find('B','mbuzi'))[0]).slice(130,330));
// domain picker, part of speech with keys
await p.locator('[data-field-id="semanticDomains"] button').first().focus(); await k('Enter'); await sleep(700); log('domains open',await f()); await p.keyboard.type('sky'); await sleep(800); await shot(p,'kb-1'); await k('ArrowDown','Enter'); await sleep(300); await tabs(3); await shot(p,'kb-2'); await k('Escape'); await sleep(500); log('after escape',await f());
await p.locator('[data-field-id="partOfSpeechId"] button').first().focus(); await k('Enter'); await sleep(600); log('pos open',await f()); await k('ArrowDown','Enter'); await sleep(600); log('pos chosen',await f());
// add an example, a meaning, delete it by keyboard
await p.getByRole('button',{name:'Add Meaning'}).focus(); await k('Enter'); await sleep(900); log('add meaning',await f()); await p.keyboard.type('kbmeaning'); await tabs(1); await sleep(900); await shot(p,'kb-3');
await p.getByRole('button',{name:'Delete Meaning 2',exact:true}).focus(); await k('Enter'); await sleep(500); log('dialog',await f()); await tabs(2); await p.getByRole('alertdialog').or(p.getByRole('dialog')).getByRole('button',{name:/^Delete/}).focus(); await k('Enter'); await sleep(1000); log('after delete',await f());
await p.getByRole('button',{name:'Next word'}).focus(); await k('Enter'); await sleep(900); log('next',await f());
const m=p.getByTestId('review-bar').getByRole('button',{name:'Mark reviewed'}); if(await m.count()){await m.focus(); await k('Enter'); await sleep(900); log('marked',await f());}
await p.locator('button:has(.i-mdi-dots-vertical)').first().focus(); await k('Enter'); await sleep(500); log('menu',await f()); await k('Escape'); await sleep(300); log('closed',await f());
await p.getByRole('button',{name:'New Word'}).focus(); await k('Enter'); await sleep(900); log('new word',await f()); await p.keyboard.type('kbword'); await tabs(5); await shot(p,'kb-4'); await p.keyboard.press('Control+Enter'); await sleep(1500); log('ctrl enter',await f(),(await find('B','kbword')).length); await shot(p,'kb-5');
await b.ctx.close();
