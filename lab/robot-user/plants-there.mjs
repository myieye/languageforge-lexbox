#!/usr/bin/env node
// Which plants still fit the built viewer: a plant that isn't put in can't be noticed.
import {readdirSync, readFileSync} from 'node:fs';
import {repo} from './app.mjs';
import {plants} from './plants.mjs';
const dir = repo + '/backend/FwLite/FwLiteShared/wwwroot/viewer';
const files = readdirSync(dir, {recursive: true}).filter((f) => f.endsWith('.js')).map((f) => readFileSync(`${dir}/${f}`, 'utf8'));
for (const [name, {find}] of Object.entries(plants)) { const n = files.filter((f) => f.includes(find)).length; if (n !== 1) console.log(name, 'is in', n, 'files'); }
