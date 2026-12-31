#!/usr/bin/env node
// node run.mjs <first seed> [count] [--actions 25] [--profile wide] [--plant name] [--verbose] [--replay file.json] [--shrink]
import {copyFileSync, mkdirSync, readFileSync, writeFileSync} from 'node:fs';
import {parseArgs} from 'node:util';
import {App} from './app.mjs';
import {history, plan} from './robot.mjs';

const {values: o, positionals: [first = '1', count = '1']} = parseArgs({allowPositionals: true, options: {
  actions: {type: 'string', default: '25'}, profile: {type: 'string', default: 'wide'}, plant: {type: 'string'}, verbose: {type: 'boolean'},
  replay: {type: 'string'}, shrink: {type: 'boolean'}, port: {type: 'string', default: '5931'}, dir: {type: 'string', default: '/tmp/robot-user'}, only: {type: 'string'}, tries: {type: 'string', default: '1'}, watch: {type: 'boolean'}, crowd: {type: 'boolean'}, kind: {type: 'string'}, found: {type: 'string', default: 'found'},
}});
const kind = o.kind ?? (o.profile === 'fw' ? 'FwData' : 'Harmony');
const template = o.dir + '/template', out = `${o.dir}/${o.found}`;
mkdirSync(out, {recursive: true});
const app = new App(+o.port, `${o.dir}/app-${o.port}`, kind);
await app.start({fresh: true});
const signature = (r) => [...new Set(r.findings.map((f) => f.kind))].join(', ');
const total = {histories: 0, actions: 0, found: 0, explained: 0};
let k = 0;
const once = (actions, extra = {}) => history(app, template, actions, {code: `h${process.pid}-${++k}`, plant: o.plant, verbose: o.verbose, watch: o.watch, crowd: o.crowd, ...extra});

try {
  if (o.replay) {
    let actions = JSON.parse(readFileSync(o.replay)).actions;
    const fails = async (list) => {
      for (let i = 0; i < +o.tries; i++) { const r = await once(list, {shot: o.replay.replace(/\.json$/, '.replay.png')}); if (r.findings.length && !/robot broke/.test(signature(r))) { copyFileSync(app.dir + '/web.log', o.replay.replace(/\.json$/, '.replay.log')); return r; } }
      return undefined;
    };
    let last = await fails(actions);
    console.log(actions.length, 'actions:', last ? signature(last) : 'nothing found');
    if (last && o.shrink) {
      for (let size = Math.ceil(actions.length / 2); size >= 1; size = size === 1 ? 0 : Math.ceil(size / 2)) {
        for (let at = 0; at < actions.length;) {
          const less = [...actions.slice(0, at), ...actions.slice(at + size)], r = less.length ? await fails(less) : undefined;
          if (r) { actions = less; last = r; console.log(actions.length, 'actions:', signature(r)); } else at += size;
        }
      }
      writeFileSync(o.replay.replace(/(\.small)?\.json$/, '.small.json'), JSON.stringify({actions, findings: last.findings, log: last.log}, null, 1));
    }
    if (last && !o.verbose) console.log(last.log.join('\n'));
  } else for (let seed = +first; seed < +first + +count; seed++) {
    const actions = plan(seed, +o.actions, o.only ? Object.fromEntries(o.only.split(',').map((a) => [a, 1])) : o.profile), started = Date.now();
    const r = await once(actions, {shot: `${out}/${seed}.png`});
    total.histories++; total.actions += r.done; total.found += r.findings.length ? 1 : 0; total.explained += r.notes.length;
    writeFileSync(`${out}/${seed}.json`, JSON.stringify({seed, profile: o.profile, actions, findings: r.findings, notes: r.notes, log: r.log, met: r.met, crowd: r.crowd}, null, 1));
    if (r.findings.length) copyFileSync(app.dir + '/web.log', `${out}/${seed}.web.log`);
    console.log(`seed ${seed}: ${((Date.now() - started) / 1000).toFixed(1)} s`, o.plant ? `planted in ${r.planted}` : '', r.findings.length ? 'FOUND ' + JSON.stringify(r.findings).slice(0, 700) : 'ok', r.notes.length ? `(${r.notes.map((n) => n.why)})` : '');
  }
  if (!o.replay) console.log(JSON.stringify(total));
} finally {
  await app.kill();
}
