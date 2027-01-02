// diff.mjs a b [n] [classRegex for paths]
import fs from 'node:fs';
const [,,fa,fb,N='30',rx]=process.argv;
function load(f){const j=JSON.parse(fs.readFileSync(f,'utf8'));const m=j.snapshot.meta;const nf=m.node_fields,ef=m.edge_fields;return {n:j.nodes,e:j.edges,s:j.strings,nf:nf.length,ef:ef.length,T:m.node_types[0],ET:m.edge_types[0],i:{type:nf.indexOf('type'),name:nf.indexOf('name'),id:nf.indexOf('id'),size:nf.indexOf('self_size'),ec:nf.indexOf('edge_count'),det:nf.indexOf('detachedness')}}}
const key=(g,o)=>{const t=g.T[g.n[o+g.i.type]];let n=g.s[g.n[o+g.i.name]];if(t==='string'||t==='concatenated string'||t==='sliced string')n='(string)';else if(t==='array')n='(array)';else if(t==='number')n='(number)';else if(t==='native')n=n.replace(/=".*/,'').slice(0,60);return t+':'+n.slice(0,70)+(g.i.det>=0&&g.n[o+g.i.det]===2?' [detached]':'')};
const A=load(fa),B=load(fb); const ids=new Set(); const ca=new Map();
for(let o=0;o<A.n.length;o+=A.nf){ids.add(A.n[o+A.i.id]);const k=key(A,o);const c=ca.get(k)??[0,0];c[0]++;c[1]+=A.n[o+A.i.size];ca.set(k,c)}
const cb=new Map(); let newSize=0; for(let o=0;o<B.n.length;o+=B.nf){const k=key(B,o);const c=cb.get(k)??[0,0,0,0];c[0]++;c[1]+=B.n[o+B.i.size];if(!ids.has(B.n[o+B.i.id])){c[2]++;c[3]+=B.n[o+B.i.size];newSize+=B.n[o+B.i.size]}cb.set(k,c)}
const rows=[...cb].map(([k,c])=>({k,dn:c[0]-(ca.get(k)?.[0]??0),ds:c[1]-(ca.get(k)?.[1]??0),nn:c[2]}));
console.log('by size'); for(const r of rows.sort((x,y)=>y.ds-x.ds).slice(0,+N))console.log(`${(r.ds/1024).toFixed(0).padStart(7)} KB ${String(r.dn).padStart(7)} (new ${r.nn}) ${r.k}`);
console.log('by count, objects'); for(const r of rows.filter(r=>/^(object|closure|native|code)/.test(r.k)).sort((x,y)=>y.dn-x.dn).slice(0,+N))console.log(`${(r.ds/1024).toFixed(0).padStart(7)} KB ${String(r.dn).padStart(7)} (new ${r.nn}) ${r.k}`);
if(rx){ const R=new RegExp(rx); const cnt=B.n.length/B.nf; const par=new Int32Array(cnt).fill(-1),pe=new Int32Array(cnt).fill(-1),first=new Int32Array(cnt+1); let p=0; for(let i=0;i<cnt;i++){first[i]=p;p+=B.n[i*B.nf+B.i.ec]}first[cnt]=p;
  const q=new Int32Array(cnt);let h=0,t=0;q[t++]=0;par[0]=0; const seen=new Uint8Array(cnt);seen[0]=1;
  while(h<t){const i=q[h++];for(let e=first[i];e<first[i+1];e++){const o=e*B.ef;const ty=B.ET[B.e[o]];if(ty==='weak')continue;const j=B.e[o+2]/B.nf;
     if(ty==='internal'&&/part of key|WeakMap/.test(B.s[B.e[o+1]]))continue; if(!seen[j]){seen[j]=1;par[j]=i;pe[j]=e;q[t++]=j}}}
  const nm=i=>B.s[B.n[i*B.nf+B.i.name]].slice(0,50); const en=e=>{const o=e*B.ef;const ty=B.ET[B.e[o]];return ty==='element'||ty==='hidden'?`[${ty==='element'?'n':'h'}]`:'.'+B.s[B.e[o+1]].slice(0,60)};
  const sig=new Map(); for(let i=0;i<cnt;i++){const o=i*B.nf;if(ids.has(B.n[o+B.i.id]))continue;if(!R.test(key(B,o)))continue; const path=[];let x=i,g=0;if(!seen[i]){path.push('(unreached)')}else while(x&&g++<400){path.push(`${nm(x)} <-${en(pe[x])}`);x=par[x]}
     const c=[];for(const z of path){if(c.at(-1)?.t===z)c.at(-1).n++;else c.push({t:z,n:1})} const s=(c.length>+(process.env.L??34)?[...c.slice(0,14),{t:"...",n:1},...c.slice(-(process.env.L??34)+16)]:c).map(z=>z.t).join('\n      '); const v=sig.get(s)??[0,c];v[0]++;sig.set(s,v)}
  for(const [s,v] of [...sig].sort((a,b)=>b[1][0]-a[1][0]).slice(0,+(process.env.P??4)))console.log('\nx'+v[0]+'\n      '+s);
}
