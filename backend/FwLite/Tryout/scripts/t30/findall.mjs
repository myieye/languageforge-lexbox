// every word is found by each of its texts, on each device
const plain=v=>typeof v==='string'?v:(v?.spans??[]).map(s=>s.text).join('');
for(const port of [5940,5941,5942]){const u=`http://localhost:${port}/api/mini-lcm/Harmony/lab/`;const g=async p=>{const r=await fetch(u+p);const t=await r.text();try{return JSON.parse(t)}catch{return t.slice(0,200)}};
 const all=await g('entries?count=10000');if(!Array.isArray(all)){console.log(port,all);continue}
 let n=0,miss=[];for(const e of all){const t=new Set();for(const m of [e.lexemeForm,e.citationForm,...e.senses.map(s=>s.gloss)])for(const [w,v] of Object.entries(m??{}))if(v&&!w.includes('audio'))t.add(plain(v));
  for(const q of t){n++;const f=await g('entries?count=1000&search='+encodeURIComponent(q));if(!Array.isArray(f)||!f.some(x=>x.id===e.id))miss.push([q,Array.isArray(f)?f.length:f])}}
 console.log(port,all.length,'words',n,'searches, not found:',JSON.stringify(miss).slice(0,600))}
