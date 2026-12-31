#!/usr/bin/env node
// node plants-check.mjs [--port 5951] [--dir ...] [--histories 3] [--kind FwData] [names...]: each fault with the actions that can show it, three at a time
import {spawn} from 'node:child_process';
import {parseArgs} from 'node:util';
import {plants} from './plants.mjs';
const {values: o, positionals: names} = parseArgs({allowPositionals: true, options: {port: {type: 'string', default: '5951'}, dir: {type: 'string', default: '/tmp/robot-user'}, histories: {type: 'string', default: '3'}, kind: {type: 'string', default: 'Harmony'}, side: {type: 'string', default: '3'}, seed: {type: 'string', default: '900000'}}});
const only = {
  late: 'type,openWord,step', twice: 'addMeaning,submit,openWord', draft: 'newWord,escape,openWord', picture: 'picture,openWord,submit', caption: 'caption,picture,openWord,submit', recording: 'record,openWord,step',
  pos: 'partOfSpeech,openWord,step', domains: 'domains,openWord,step', link: 'link,openWord', unlink: 'link,unlink,openWord,reload', hiddenMeaning: 'addMeaning,escape,openWord', hiddenWord: 'newWord,escape,openWord',
  hiddenCaption: 'caption,picture,escape,openWord', overwrite: 'lostAnswer', move: 'move,addMeaning,openWord', moveExample: 'move,addExample,openWord', subsense: 'deleteMeaning,openWord', variant: 'variant,openWord',
  hiddenTask: 'task', hiddenAddWord: 'addWords', project: 'otherProject,newWord,escape', stray: 'typeOver', blindSave: 'sameTask', blindAddWords: 'sameAdd', silentRefusal: 'sameTask', silentNote: 'sameText,sameWindows,openWord', silentDeleted: 'sameText,openWord',
};
const wanted = names.length ? names : Object.keys(plants);
const one = (name, port) => new Promise((done) => {
  let out = '';
  const c = spawn('node', [import.meta.dirname + '/run.mjs', o.seed, o.histories, '--actions', name === 'overwrite' ? '5' : '14', '--plant', name, '--only', only[name] ?? 'type', '--port', port, '--dir', o.dir, '--kind', o.kind, '--found', 'planted-' + name]);
  c.stdout.on('data', (d) => (out += d)); c.stderr.on('data', (d) => (out += d));
  c.on('exit', () => {
    const rows = out.split('\n').filter((l) => l.startsWith('seed ')), found = rows.filter((l) => l.includes('FOUND'));
    console.log(`${found.length ? 'noticed' : 'MISSED '} ${name}: ${found.length} of ${rows.length}, put in ${rows.map((l) => l.match(/planted in (\d+)/)?.[1])}; ${[...new Set(found.flatMap((l) => [...l.matchAll(/"kind":"([^"]+)"/g)].map((m) => m[1])))].join(', ')}${rows.length ? '' : out.slice(0, 300)}`);
    done();
  });
});
await Promise.all(Array.from({length: +o.side}, async (_, i) => { while (wanted.length) await one(wanted.shift(), String(+o.port + i)); }));
