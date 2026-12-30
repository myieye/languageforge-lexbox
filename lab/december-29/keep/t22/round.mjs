import {log,words,find,brief,exchange,cli,T} from './lib.mjs'; import fs from 'fs'; import {execSync} from 'child_process';
const ws=process.argv.slice(2); const f=T+'/worlds/ui/fw/lab/lab.fwdata';
await exchange('A','B','A'); fs.copyFileSync(f,T+'/r0.fwdata'); cli('sync'); log(execSync(`N=${process.env.N??3500} python3 filt.py r0.fwdata ${f}`,{cwd:T,encoding:'utf8'})); await exchange('A','B','A'); cli('sync');
const m=async d=>Object.fromEntries((await words(d)).map(e=>[e.id,brief(e)])); const [a,b]=[await m('A'),await m('B')];
for(const id of new Set([...Object.keys(a),...Object.keys(b)])) if(a[id]!==b[id]) log('<<<< DIFFER',a[id],b[id]);
for(const w of ws)for(const e of await find('B',w))log(brief(e)); cli('check');
