// Writes the example words of the standard semantic domains to src/lib/semantic-domains/example-words.en.json.
// Usage: node generate-semantic-domain-words.js <path to SemDom.xml>
// SemDom.xml is in the SIL.LCModel NuGet package, under contentFiles/Templates.
import {readFileSync, writeFileSync} from 'node:fs';

const [source] = process.argv.slice(2);
if (!source) throw new Error('Pass the path to SemDom.xml');
const target = new URL('src/lib/semantic-domains/example-words.en.json', import.meta.url);

const entities = {lt: '<', gt: '>', amp: '&', quot: '"', apos: '\''};
const decode = (text) => text.replace(/&(\w+);/g, (_, name) => entities[name] ?? `&${name};`);

// Slurs against people, left out because a search can show them to somebody who typed something else.
// Swear words and words for sex and body parts stay: people look them up for a dictionary.
const slurs = new Set([
  'be crippled', 'cripple', 'cripple (n)', 'crippled', 'lame (n)',
  'be dumb', 'dumb person', 'freak', 'harelip', 'leper', 'midget',
  'feeble minded', 'retard', 'retarded', 'mild retardation', 'severe retardation',
  'half-breed', 'negro', 'heathen', 'homo', 'sissy', 'sissified',
]);
// Ordinary words that are slurs only in these domains
const slursByDomain = {
  'a01a1900-fc1f-462e-ba3d-ae822711b034': ['vegetable'], // Mental illness
  '995751ef-d71b-429c-a4ee-032f5b309bd7': ['red', 'yellow'], // Types of people
  '6cbdaf94-8e2c-4b26-936a-d2f86d158250': ['red', 'yellow'], // Race
};

/** @type {Record<string, string[]>} */
const wordsByDomain = {};
let words = [];
let domainSlurs = [];
// A domain's own questions come before its subdomains, so words belong to the domain opened last.
const pattern = /<CmSemanticDomain guid="([^"]+)">|<ExampleWords>\s*<AUni ws="en">([^<]*)<\/AUni>/g;
for (const [, guid, exampleWords] of readFileSync(source, 'utf8').matchAll(pattern)) {
  if (guid) {
    words = wordsByDomain[guid.toLowerCase()] = [];
    domainSlurs = slursByDomain[guid.toLowerCase()] ?? [];
    continue;
  }
  for (const part of decode(exampleWords).split(/[,;](?![^(]*\))/)) {
    const word = part.replace(/\s+/g, ' ').trim();
    if (!word || words.includes(word) || slurs.has(word) || domainSlurs.includes(word)) continue;
    words.push(word);
  }
}

const sorted = Object.entries(wordsByDomain).filter(([, w]) => w.length).sort(([a], [b]) => a < b ? -1 : 1);
writeFileSync(target, JSON.stringify(Object.fromEntries(sorted.map(([guid, w]) => [guid, w.join('; ')])), null, 2) + '\n');
console.log(`${sorted.length} domains`);
