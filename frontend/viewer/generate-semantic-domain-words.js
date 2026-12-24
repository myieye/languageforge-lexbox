// Writes the example words of the standard semantic domains to src/lib/semantic-domains/example-words.en.json.
// Usage: node generate-semantic-domain-words.js <path to SemDom.xml>
// SemDom.xml is in the SIL.LCModel NuGet package, under contentFiles/Templates.
import {readFileSync, writeFileSync} from 'node:fs';

const [source] = process.argv.slice(2);
if (!source) throw new Error('Pass the path to SemDom.xml');
const target = new URL('src/lib/semantic-domains/example-words.en.json', import.meta.url);

const entities = {lt: '<', gt: '>', amp: '&', quot: '"', apos: '\''};
const decode = (text) => text.replace(/&(\w+);/g, (_, name) => entities[name] ?? `&${name};`);

/** @type {Record<string, string[]>} */
const wordsByDomain = {};
let words = [];
// A domain's own questions come before its subdomains, so words belong to the domain opened last.
const pattern = /<CmSemanticDomain guid="([^"]+)">|<ExampleWords>\s*<AUni ws="en">([^<]*)<\/AUni>/g;
for (const [, guid, exampleWords] of readFileSync(source, 'utf8').matchAll(pattern)) {
  if (guid) {
    words = wordsByDomain[guid.toLowerCase()] = [];
    continue;
  }
  for (const part of decode(exampleWords).split(/[,;](?![^(]*\))/)) {
    const word = part.replace(/\s+/g, ' ').trim();
    if (word && !words.includes(word)) words.push(word);
  }
}

const sorted = Object.entries(wordsByDomain).filter(([, w]) => w.length).sort(([a], [b]) => a < b ? -1 : 1);
writeFileSync(target, JSON.stringify(Object.fromEntries(sorted.map(([guid, w]) => [guid, w.join('; ')])), null, 2) + '\n');
console.log(`${sorted.length} domains`);
