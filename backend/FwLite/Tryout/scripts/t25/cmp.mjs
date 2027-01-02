// compares two devices' words field by field
import {words,log,brief} from './lib.mjs'; import {execFileSync} from 'child_process';
export const flat=(o,p='',r={})=>{if(Array.isArray(o))o.forEach((x,i)=>flat(x,`${p}[${i}]`,r));else if(o&&typeof o==='object'){if(o.spans)r[p]=o.spans.map(s=>s.text).join('');else for(const k in o)flat(o[k],p+'.'+k,r)}else if(o!=null&&o!==''&&o!==false)r[p]=o;return r};
export const srv=async()=>JSON.parse(execFileSync('bash',['-c',`. ${process.cwd()}/env.sh; nt world ${process.env.WORLD??'up'} json srv`],{encoding:'utf8',maxBuffer:1e9}).replace(/^[^{]*/,'')).Entries;
const low=o=>Array.isArray(o)?o.map(low):o&&typeof o==='object'?Object.fromEntries(Object.entries(o).map(([k,v])=>[k[0].toLowerCase()+k.slice(1),low(v)])):o;
export async function cmp(an,A,bn,B,skip=/deletedAt|valuesAreSynced|order$|maybeId|(variants|variantOf|omponents|omplexForms)\[\d+\]\.id/){let n=0;const m=Object.fromEntries(B.map(e=>[e.id,e]));
 for(const e of A){const w=Object.values(e.lexemeForm)[0];if(!m[e.id]){log(`  only ${an}: ${w}`);n++;continue}const a=flat(e),b=flat(m[e.id]);delete m[e.id];for(const k of new Set([...Object.keys(a),...Object.keys(b)]))if(a[k]!==b[k]&&!skip.test(k)){n++;if(n<30)log(`  ${w}${k}: ${an}=${a[k]} ${bn}=${b[k]}`)}}
 for(const e of Object.values(m)){log(`  only ${bn}: ${Object.values(e.lexemeForm)[0]}`);n++} log(`== ${an}/${bn}: ${n} differences`);return n}
export const OLD=/customFields|variantOf|variants|parentSenseId|deletedAt|order$|maybeId/;
if(process.argv[1].endsWith('cmp.mjs')){const [x,y]=process.argv.slice(2);const g=async d=>d==='srv'?low(await srv()):await words(d);await cmp(x,await g(x),y,await g(y))}
