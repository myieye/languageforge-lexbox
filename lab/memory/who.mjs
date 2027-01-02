// who.mjs snap regex : for nodes matching name, the immediate retainers, up several levels (all edges, not only shortest): prints tree of retainer kinds with counts
import fs from 'node:fs';
const [,,f,rx,depth='3',prev]=process.argv; const j=JSON.parse(fs.readFileSync(f,'utf8')); const m=j.snapshot.meta,nf=m.node_fields.length,ef=m.edge_fields.length,T=m.node_types[0],ET=m.edge_types[0];
const ec=m.node_fields.indexOf('edge_count'),ID=m.node_fields.indexOf('id'); const cnt=j.nodes.length/nf; const first=new Int32Array(cnt+1);let p=0;for(let i=0;i<cnt;i++){first[i]=p;p+=j.nodes[i*nf+ec]}first[cnt]=p;
const old=new Set(); if(prev){const k=JSON.parse(fs.readFileSync(prev,'utf8'));for(let i=0;i<k.nodes.length;i+=nf)old.add(k.nodes[i+ID])}
const indeg=new Int32Array(cnt+1);for(let e=0;e<p;e++)indeg[j.edges[e*ef+2]/nf+1]++;for(let i=0;i<cnt;i++)indeg[i+1]+=indeg[i];const inE=new Int32Array(p),pos=indeg.slice(),from=new Int32Array(p);for(let i=0;i<cnt;i++)for(let e=first[i];e<first[i+1];e++){from[e]=i;inE[pos[j.edges[e*ef+2]/nf]++]=e}
const nm=i=>T[j.nodes[i*nf]]+':'+j.strings[j.nodes[i*nf+1]].slice(0,60); const en=e=>{const t=ET[j.edges[e*ef]];return t==='element'||t==='hidden'?'[]':(t==='weak'?'~':'')+'.'+j.strings[j.edges[e*ef+1]].slice(0,60)};
const R=new RegExp(rx); let set=[];for(let i=0;i<cnt;i++)if(R.test(nm(i))&&!old.has(j.nodes[i*nf+ID]))set.push(i); console.log(rx,set.length);
const walk=(s,d,ind,seen)=>{const g=new Map();for(const i of s)for(let x=indeg[i];x<indeg[i+1];x++){const e=inE[x],q=from[e];if(seen.has(q))continue;const k=nm(q)+' '+en(e);if(!g.has(k))g.set(k,new Set());g.get(k).add(q)}
 for(const [k,v] of [...g].sort((a,b)=>b[1].size-a[1].size).slice(0,+(process.env.W??5))){console.log(ind+v.size+' '+k);if(d>1)walk([...v],d-1,ind+'  ',new Set([...seen,...v]))}};
walk(set,+depth,'  ',new Set(set));
