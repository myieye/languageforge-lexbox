#!/usr/bin/env node
// node summary.mjs <dir> [<first>-<last>...]: histories, actions, meetings with the second person and findings, per profile
import {readdirSync, readFileSync} from 'node:fs';
const [dir, ...ranges] = process.argv.slice(2), inRange = (n) => !ranges.length || ranges.some((r) => { const [a, b] = r.split('-').map(Number); return n >= a && n <= (b ?? a); });
const by = {};
for (const f of readdirSync(dir + '/found').filter((f) => /^\d+\.json$/.test(f) && inRange(+f.slice(0, -5))).sort((a, b) => parseInt(a) - parseInt(b))) {
  const h = JSON.parse(readFileSync(`${dir}/found/${f}`)), p = (by[h.profile] ??= {histories: 0, actions: 0, met: {}, kinds: {}});
  p.histories++; p.actions += h.actions.length;
  for (const [k, n] of Object.entries(h.met ?? {})) p.met[k] = (p.met[k] ?? 0) + n;
  for (const k of new Set(h.findings.map((x) => x.kind + (x.moment ? ` [${x.moment}]` : '')))) (p.kinds[k] ??= []).push(h.seed);
}
for (const [name, p] of Object.entries(by)) {
  console.log(`${name}: ${p.histories} histories, ${p.actions} actions; met ${JSON.stringify(p.met)}`);
  for (const [k, seeds] of Object.entries(p.kinds)) console.log(`   ${k}: ${seeds.join(' ')}`);
}
