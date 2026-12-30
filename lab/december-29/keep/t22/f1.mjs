import {start,shot,sleep,log,words,find,brief,open,openMenu,exchange,put,fld,btns,PORT} from './lib.mjs';
const add=async e=>{const r=await fetch(`http://localhost:${PORT.A}/api/test/lab/add-new-entry`,{method:'POST',headers:{'content-type':'application/json'},body:JSON.stringify(e)});if(!r.ok)log(r.status,(await r.text()).slice(0,300))};
const rich=(ws,t)=>({[ws]:{spans:[{text:t,ws}]}}); const id=()=>crypto.randomUUID();
const S=(eid,g,x={})=>({id:id(),entryId:eid,gloss:g,definition:{},semanticDomains:[],exampleSentences:[],pictures:[],...x});
const E=(lex,mk,x={})=>{const i=id();return {id:i,lexemeForm:lex,citationForm:{},literalMeaning:{},note:{},morphType:'Stem',senses:mk(i),components:[],complexForms:[],complexFormTypes:[],variantOf:[],variants:[],publishIn:[],...x}};
if(!(await find('A','kupita')).length){
await add(E({seh:'kupita'},i=>Array.from({length:60},(_,n)=>S(i,{en:`go sense ${n+1}`},{definition:rich('en','definition number '+(n+1)+' '.repeat(1)+'with some more words to fill the line')}))));
await add(E({seh:'chinthucholemberapokhalanyengondinyengozaitalikwambiri'.repeat(3)},i=>[S(i,{en:'averyveryverylongglosswithoutanyspacesatall'.repeat(4)},{definition:rich('en','long text '.repeat(900))})],{note:rich('en','Long note. '.repeat(300))}));
await add(E({seh:'كتاب المدرسة'},i=>[S(i,{en:'school book'},{definition:rich('en','كتاب (book) used at school')}),S(i,{})]));
await add(E({seh:'ภาษาไทย'},i=>[S(i,{en:'Thai language'})]));
await add(E({seh:'nothing'},i=>[]));}
const {ctx,page}=await start('A');
let n=0; for(const w of ['kupita','chinthuchole','كتاب المدرسة','ภาษาไทย','nothing']){const e=(await words('A')).find(e=>(e.lexemeForm.seh??'').startsWith(w)); const t0=Date.now(); await open(page,e.id); log(w.slice(0,8),Date.now()-t0,'ms', 'overflow',await page.evaluate(()=>document.documentElement.scrollWidth-innerWidth)); await shot(page,'f1-'+n++)}
await page.goto('/project/lab/browse'); await sleep(2500); await page.getByRole('button',{name:'Headword'}).click(); await sleep(400); await page.getByText('Gloss A-Z').click(); await sleep(1200); await shot(page,'f1-list'); await btns(page);
await page.getByRole('button',{name:/Go to letter/}).click(); await sleep(500); await shot(page,'f1-letters');
await ctx.close();
