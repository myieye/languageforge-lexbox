import type {FieldWorksRepo} from '../e2e/helpers/fieldworks-repo';
import type {Client, Project} from './client';
import type {Ledger} from './ledger';

export interface Rehearsed extends Project {
  ledger: Ledger;
  /** Words of the project itself that nobody has edited yet */
  untouched: string[];
  fieldWorks: FieldWorksRepo;
  /** What already differed between FieldWorks and FW Lite before the update */
  knownDifferences: Set<string>;
}
function newWord(text: string): object {
  return {
    lexemeForm: {seh: text},
    citationForm: {seh: `${text} c`},
    note: {en: {spans: [{text: `${text} n`, ws: 'en'}]}},
    senses: [{
      gloss: {en: `${text} g`, pt: `${text} p`},
      definition: {en: {spans: [{text: `${text} d`, ws: 'en'}]}},
      exampleSentences: [{sentence: {seh: {spans: [{text: `${text} s`, ws: 'seh'}]}}}],
    }],
  };
}

/** A few edits of every kind in one client: new words, changed and added meanings, a deleted word */
export async function editIn(client: Client, project: Rehearsed): Promise<void> {
  const {ledger} = project;
  const by = `${project.code}-${client.name}`;
  const word = ledger.text(by);
  const created = await client.createEntry(project, newWord(word));
  for (const suffix of 'cngpds') ledger.write(created.id, suffix, `${word} ${suffix}`);

  const gloss = ledger.text(by);
  const changed = take(project);
  await client.changeEntry(project, changed, e => { e.senses[0].gloss['en'] = gloss; });
  ledger.write(changed, 'gloss en', gloss);

  const sense = ledger.text(by);
  await client.changeEntry(project, changed, e => {
    e.senses.push({...structuredClone(e.senses[0]), id: crypto.randomUUID(), gloss: {en: sense}, definition: {}, exampleSentences: [], pictures: []});
  });
  ledger.write(changed, 'second meaning', sense);

  // The same word a second time: later edits must win
  const again = ledger.text(by);
  await client.changeEntry(project, created.id, e => { e.citationForm['seh'] = again; });
  ledger.write(created.id, 'c', again);

  const gone = take(project);
  await client.deleteEntry(project, gone);
  ledger.delete(gone);
}

/** Edits of FieldWorks: two words, and another field of the word that was given */
export async function editInFieldWorks(project: Rehearsed, alsoIn?: string): Promise<void> {
  await project.fieldWorks.pull();
  for (const [id, ws] of [[take(project), 'en'], [take(project), 'pt'], ...alsoIn ? [[alsoIn, 'pt']] : []]) {
    const text = project.ledger.text(`${project.code}-fieldworks`);
    await project.fieldWorks.changeGloss(id, ws, text);
    project.ledger.write(id, `gloss ${ws}`, text);
  }
}

export function take(project: Rehearsed): string {
  const id = project.untouched.shift();
  if (!id) throw new Error(`No untouched words left in ${project.code}`);
  return id;
}

