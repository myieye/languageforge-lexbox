// Experiment only. Writes SIL's English questions, and the full domain list for the demo project.
// Usage: node generate-lab-domains.js <path to SemDom.xml>
import {readFileSync, writeFileSync} from 'node:fs';

const source = readFileSync(process.argv[2], 'utf8');
const entities = {lt: '<', gt: '>', amp: '&', quot: '"', apos: '\''};
const decode = (text) => text.replace(/&(\w+);/g, (_, name) => entities[name] ?? `&${name};`);
const oneLine = (items) => `[\n${items.map(item => JSON.stringify(item)).join(',\n')}\n]\n`;

const questions = {};
let current;
for (const [, guid, question] of source.matchAll(/<CmSemanticDomain guid="([^"]+)">|<Question>\s*<AUni ws="en">([^<]*)<\/AUni>/g)) {
  if (guid) current = questions[guid.toLowerCase()] = [];
  else current.push(decode(question).replace(/^\(\d+\)\s*/, '').trim());
}
writeFileSync('src/lib/semantic-domains/questions.en.json',
  `{\n${Object.entries(questions).map(([id, list]) => `${JSON.stringify(id)}:${JSON.stringify(list)}`).join(',\n')}\n}\n`);

const template = JSON.parse(readFileSync('../../backend/FwLite/LcmCrdt/Templates/blank-project-template.json', 'utf8'));
const domains = template.SemanticDomains.map(d => [d.Id, d.Code, d.Name.en])
  .sort((a, b) => a[1].localeCompare(b[1], 'en', {numeric: true}));
writeFileSync('src/project/demo/demo-domains.json', oneLine(domains));
