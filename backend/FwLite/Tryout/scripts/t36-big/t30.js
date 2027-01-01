g.done30=[]; const tm=[];
const head=async()=>{const d=B.getByRole('dialog').last();return (await d.locator('strong').first().innerText({timeout:800}).catch(()=>'-')).replace(/\s+/g,' ')};
for(let i=0;i<30;i++){ const dl=B.getByRole('dialog').last();
 const h=await head(); if(h==='-'){await shot(B,'t5_'+i);await txt(B,300);const more=B.getByRole('button',{name:/more|continue|next|keep/i}).first();if(!await more.isVisible().catch(()=>false)){log('stopped at',i);break}log('press',await more.innerText());await more.click();await wait(1500)}
 await inp(B,'gloss',0,B.getByRole('dialog').last()).click(); await B.keyboard.type('task '+i+' zz',{delay:15});
 if(i===12)B.sy=fetch(url('B')+'/api/test/lab/lab-http?url=http://127.0.0.1:5748',{method:'POST'}).then(r=>r.text());
 const h1=await head(); const t=performance.now(); await B.getByRole('button',{name:/^Next$/}).click(); 
 for(let k=0;k<200;k++){if(await head()!==h1)break;await wait(20)}
 tm.push(Math.round(performance.now()-t)); done30.push(h1); 
}
await wait(900);await shot(B,'t6');await txt(B,300);log(tm); log(done30.join(' ')); log(await B.sy);
