import {start,shot,sleep,log,words,find,brief,open,openMenu,exchange,put,fld,btns,get} from './lib.mjs';
const b=await start('B'), a=await start('A'); const B=b.page,A=a.page;
await exchange('A','B','A');
const ids={}; for(const w of ['mbuzi','moto','maji','mwana','njira']) ids[w]=(await find('B',w))[0].id;
const bar=async p=>{const x=p.getByTestId('review-bar');return (await x.count())?(await x.innerText()).replace(/\s+/g,' '):'(no bar)'};
await open(A,ids.mbuzi); log('before any mark',await bar(A)); await openMenu(A,/Mark reviewed/); await sleep(800); log('A after mark',await bar(A)); await shot(A,'r1-phone');
await open(A,ids.moto); log('moto A',await bar(A));
await exchange('A','B'); await open(B,ids.mbuzi); log('B sees',await bar(B));
// B offline changes mbuzi; A offline marks again after own edit
await put(B,fld(B,'gloss',1),'chèvre'); await sleep(500); log('B after own edit',await bar(B)); 
await open(A,ids.mbuzi); await put(A,fld(A,'definition'),'A def goat'); await sleep(500); log('A after own edit',await bar(A));
await A.getByTestId('review-bar').getByRole('button',{name:'Mark reviewed'}).click(); await sleep(800); log('A marked',await bar(A));
// a moto edit on B, mark by A at the same time without having seen it
await open(B,ids.moto); await put(B,fld(B,'gloss'),'fire B'); await open(A,ids.moto); await A.getByTestId('review-bar').getByRole('button',{name:'Mark reviewed'}).click(); await sleep(600); log('A moto',await bar(A));
await exchange('A','B','A'); await sleep(1500); log('after sync: A moto (open)',await bar(A)); log('B moto (open)',await bar(B)); await shot(A,'r1-changed');
await open(A,ids.mbuzi); log('A mbuzi',await bar(A)); await A.getByRole('button',{name:'What changed'}).click().catch(e=>log('none')); await sleep(600); log(await bar(A)); await shot(A,'r1-what');
await open(B,ids.mbuzi); log('B mbuzi',await bar(B));
// type and press mark without leaving the field
await fld(A,'definition').click(); await A.keyboard.press('End'); await A.keyboard.type(' typed'); await A.getByTestId('review-bar').getByRole('button',{name:'Mark reviewed'}).click(); await sleep(1000); log('A typed+mark',await bar(A)); 
await exchange('A','B'); await sleep(1000); log('B mbuzi',await bar(B),brief((await find('B','mbuzi'))[0]).slice(0,400));
// review list on B
await B.goto('/project/lab/browse'); await sleep(2500); await shot(B,'r1-list'); await btns(B.locator('main').first());
const tr=B.getByRole('button',{name:/to review/}).first(); await tr.click(); await sleep(1200); await shot(B,'r1-toreview');
await b.ctx.close(); await a.ctx.close();
