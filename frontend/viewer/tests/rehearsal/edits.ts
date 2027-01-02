import type {ICustomFieldDefinition, IExampleSentence} from '../../src/lib/dotnet-types';
import type {FieldWorksRepo} from '../e2e/helpers/fieldworks-repo';
import type {Client, Project} from './client';
import {inRelease2, type Ledger} from './ledger';

export interface Rehearsed extends Project {
  ledger: Ledger;
  /** Words of the project itself that nobody has edited yet */
  untouched: string[];
  fieldWorks: FieldWorksRepo;
  /** What already differed between FieldWorks and FW Lite before the update */
  knownDifferences: Set<string>;
  /** What release 2's edits left, for FieldWorks and older apps to work on */
  linked: Linked[];
  /** Words that were made in a client and that FieldWorks has, for merging them there */
  made: string[];
  /** Made in FieldWorks: one to change, one to delete */
  reversals?: {changed: string, deleted: string};
}

interface Linked {
  /** Has texts in custom fields, a variant and a complex form */
  word: string;
  variant: string;
  complexForm: string;
}

function rich(ws: string, text: string): object {
  return {[ws]: {spans: [{text, ws}]}};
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

async function createWord(client: Client, project: Rehearsed): Promise<string> {
  const word = project.ledger.make(project.ledger.text(`${project.code}-${client.name}`));
  const {id} = await client.createEntry(project, newWord(word));
  for (const suffix of 'cngpds') project.ledger.write(id, suffix, `${word} ${suffix}`);
  project.made.push(id);
  return id;
}

/** A few edits of every kind in one client: new words, changed and added meanings, a deleted word */
export async function editIn(client: Client, project: Rehearsed): Promise<void> {
  const {ledger} = project;
  const by = `${project.code}-${client.name}`;
  const created = {id: await createWord(client, project)};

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

/** What only release 2 has: texts in custom fields that are written, changed and emptied, a variant and a complex form. Nobody can write reversal entries in the app. */
export async function editRelease2In(client: Client, project: Rehearsed): Promise<void> {
  const {ledger} = project;
  const by = `${project.code}-${client.name}-r2`;
  const content = await client.content(project);
  const fields = [...content].filter(([key]) => key.startsWith('custom-fields ')).map(([, f]) => f as ICustomFieldDefinition);
  const types = (list: string) => [...content].filter(([key]) => key.startsWith(`${list} `)).map(([, t]) => t as {id: string, name: object});
  const write = async (entryId: string, name: string, texts: string[]) => {
    const field = fields.find(f => f.name === name);
    if (!field) return; // FieldWorks deleted it
    const ws = name === 'Plural' ? 'seh' : 'en';
    for (const text of texts) {
      await client.changeEntry(project, entryId, e => {
        const owner = field.class === 'LexSense' ? e.senses[0] : e;
        const others = owner.customFields?.texts ?? {};
        delete others[field.id];
        owner.customFields = {texts: {...others, ...text ? {[field.id]: rich(ws, text)} : {}}} as typeof owner.customFields;
      });
      if (text) ledger.write(entryId, inRelease2 + name, text);
      else ledger.empty(inRelease2 + name, entryId);
    }
  };

  const word = await createWord(client, project);
  await write(word, 'Plural', [ledger.text(by), ledger.text(by)]);
  await write(word, 'Singular', [ledger.text(by)]);
  await write(word, 'Parsing Note', [ledger.text(by)]);
  await write(take(project), 'Plural', [ledger.text(by), '']);

  const variant = await createWord(client, project);
  for (let round = 0; round < 2; round++) {
    const comment = ledger.text(by);
    await client.changeEntry(project, variant, e => {
      if (round) e.variantOf[0].comment = rich('en', comment) as typeof e.variantOf[0]['comment'];
      else e.variantOf.push({variantEntryId: variant, mainEntryId: word, types: types('variant-types').slice(0, 1), hideMinorEntry: true, comment: rich('en', comment)} as unknown as typeof e.variantOf[0]);
    });
    ledger.write(variant, `${inRelease2}comment`, comment);
  }

  const complexForm = await createWord(client, project);
  await client.changeEntry(project, complexForm, e => {
    e.components.push({complexFormEntryId: complexForm, componentEntryId: word} as typeof e.components[0]);
    if (!e.complexFormTypes.length) e.complexFormTypes.push(types('complex-form-types')[0] as typeof e.complexFormTypes[0]);
  });

  project.linked.push({word, variant, complexForm});
}

/** An app that doesn't know them works on words that have custom fields, variants and reversal entries */
export async function editLinkedIn(client: Client, project: Rehearsed): Promise<void> {
  const {ledger} = project;
  const [kept, gone] = project.linked.splice(0, 2);
  const gloss = ledger.text(`${project.code}-${client.name}-linked`);
  await client.changeEntry(project, kept.word, e => { e.senses[0].gloss['en'] = gloss; });
  ledger.write(kept.word, 'g', gloss);
  project.linked.push(kept);
  // Its variant and its complex form stay, without the link, and its reversal entries too
  await client.deleteEntry(project, gone.word);
  ledger.delete(gone.word);
  ledger.forget(gone.variant, `${inRelease2}comment`);
  project.made = project.made.filter(id => id !== gone.word);
}

/** FieldWorks changes what release 2 synced: a text in a custom field, the comment on a variant and a reversal entry */
export async function editRelease2InFieldWorks(project: Rehearsed): Promise<void> {
  const {ledger, fieldWorks} = project;
  const {word, variant} = project.linked[0];
  await fieldWorks.pull();
  for (const [id, field] of [[word, `${inRelease2}Plural`], [variant, `${inRelease2}comment`]]) {
    const text = ledger.text(`${project.code}-fieldworks-r2`);
    await fieldWorks.replaceText(`>${ledger.get(id, field)}<`, `>${text}<`);
    ledger.write(id, field, text);
  }

  if (project.reversals) {
    const {changed, deleted} = project.reversals;
    const text = ledger.text(`${project.code}-fieldworks-r2`);
    await fieldWorks.replaceText(`>${ledger.getReversal(changed)}<`, `>${text}<`);
    ledger.writeReversal(changed, text);
    await fieldWorks.changeFiles(content => content.replace(new RegExp(`<ReversalIndexEntry\\s+guid="${deleted}">[\\s\\S]*?</ReversalIndexEntry>`), ''));
    ledger.deleteReversal(deleted);
  }
  const sense = /class="LexSense"\s+guid="([^"]+)"/.exec(await fieldWorks.getEntry(word))![1];
  const reversal = (inside = '') => {
    const id = crypto.randomUUID();
    const text = ledger.text(`${project.code}-fieldworks-r2`);
    ledger.writeReversal(id, text);
    return {id, xml: `<ReversalIndexEntry guid="${id}"><ReversalForm><AUni ws="en">${text}</AUni></ReversalForm><Senses><refseq guid="${sense}" t="r" /></Senses>${inside}</ReversalIndexEntry>`};
  };
  const parent = reversal(`<Subentries>${reversal().xml}</Subentries>`);
  const gone = reversal();
  await fieldWorks.changeFiles((content, file) => file.endsWith('en.reversal') ? content.replace('</Reversal>', () => `${parent.xml}${gone.xml}</Reversal>`) : content);
  project.reversals = {changed: parent.id, deleted: gone.id};
}

/** Custom fields are defined in FieldWorks only: a new one with a text, another label for one, and one deleted */
export async function changeFieldsInFieldWorks(project: Rehearsed): Promise<void> {
  const {ledger, fieldWorks} = project;
  const {word} = project.linked[0];
  const text = ledger.text(`${project.code}-fieldworks-dialect`);
  await fieldWorks.pull();
  await fieldWorks.changeFiles((content, file) => file.endsWith('.CustomProperties')
    ? content
      .replace('<AdditionalFields>', start => `${start}<CustomField class="LexEntry" key="LexEntryDialect" name="Dialect" type="String" wsSelector="-1" />`)
      .replace(/<CustomField\s[^>]*key="LexEntrySingular"[^>]*\/>/, '')
      .replace('key="LexSenseParsing Note"', key => `${key} label="Parsing remark"`)
    : content
      .replace(/<Custom\s+name="Singular">[\s\S]*?<\/Custom>\s*/g, '')
      .replace(new RegExp(`<LexEntry\\s+guid="${word}">`), start => `${start}<Custom name="Dialect"><Str><Run ws="en">${text}</Run></Str></Custom>`));
  ledger.empty(`${inRelease2}Singular`);
  ledger.write(word, `${inRelease2}Dialect`, text);
}

/** The XML of the word that stays, in the files of FLEx Bridge: an entry's note is called Comment, and what is in an ordered list is an ownseq with a class */
export function mergeEntries(from: string, into: string): string {
  const inside = (entry: string, name: string) => new RegExp(`<${name}>([\\s\\S]*)</${name}>`).exec(entry)?.[1] ?? '';
  const append = (entry: string, name: string, more: string) => {
    if (!more.trim()) return entry;
    const end = entry.lastIndexOf(`</${name}>`);
    return end < 0
      ? entry.replace('</LexEntry>', () => `<${name}>${more}</${name}></LexEntry>`)
      : entry.slice(0, end) + more + entry.slice(end);
  };
  // FieldWorks keeps the headword as an allomorph, which is the only sign that this was a merge
  const headword = inside(from, 'LexemeForm').replace(/^\s*<(\w+)(\s[\s\S]*)<\/\1>\s*$/, (_, type: string, rest: string) => `<ownseq class="${type}"${rest}</ownseq>`);
  if (!headword.startsWith('<ownseq ')) throw new Error('The merged word has no headword');
  for (const name of ['MorphoSyntaxAnalyses', 'Senses']) into = append(into, name, inside(from, name));
  into = append(into, 'AlternateForms', headword + inside(from, 'AlternateForms'));
  const note = /(<Comment>\s*<AStr\s[^>]*>\s*<Run\s[^>]*>)([^<]*)/;
  const text = note.exec(from)?.[2];
  if (!text || !note.test(into)) throw new Error('Both words need a note');
  return into.replace(note, (_, start: string, own: string) => `${start}${own}; ${text}`);
}

/** FieldWorks merges a word into another, like its "Merge with entry": the meanings go over with their ids, the headword and the note too */
export async function mergeInFieldWorks(project: Rehearsed, source: string, target: string): Promise<void> {
  const {ledger, fieldWorks} = project;
  await fieldWorks.pull();
  const from = await fieldWorks.getEntry(source);
  const into = await fieldWorks.getEntry(target);
  const merged = mergeEntries(from, into);
  // What linked to the merged word, such as a complex form, links to the one that stays
  await fieldWorks.changeFiles(content => content.replace(from, '').replace(into, () => merged).replaceAll(`guid="${source}"`, `guid="${target}"`));
  project.made = project.made.filter(id => id !== source);
  ledger.merge(source, target, ['g', 'p', 'd', 's', 'n']);
}

/**
 * Somebody who doesn't know that FieldWorks merges this word changes a gloss in it, and adds an example, a meaning with an example and a complex form.
 * `ledgerWord` is the one that has the gloss in the ledger by now.
 */
export async function editMergedIn(client: Client, project: Rehearsed, word: string, ledgerWord: string) {
  const {ledger} = project;
  const text = (what: string) => ledger.text(`${project.code}-${client.name}-late-${what}`);
  const texts = {gloss: text('gloss'), example: text('example'), meaning: text('meaning'), 'example of the meaning': text('meaning-example')};
  const example = (sentence: string) => ({id: crypto.randomUUID(), sentence: rich('seh', sentence)}) as unknown as IExampleSentence;
  await client.changeEntry(project, word, e => { e.senses[0].gloss['en'] = texts.gloss; });
  ledger.write(ledgerWord, ledgerWord === word ? 'g' : `${word.slice(0, 8)} g`, texts.gloss);
  await client.changeEntry(project, word, e => { e.senses[0].exampleSentences.push(example(texts.example)); });
  await client.changeEntry(project, word, e => {
    e.senses.push({...structuredClone(e.senses[0]), id: crypto.randomUUID(), gloss: {en: texts.meaning}, definition: {},
      exampleSentences: [example(texts['example of the meaning'])], pictures: []});
  });
  const complexForm = take(project);
  const types = [...await client.content(project)].filter(([key]) => key.startsWith('complex-form-types ')).map(([, t]) => t);
  await client.changeEntry(project, complexForm, e => {
    e.components.push({complexFormEntryId: complexForm, componentEntryId: word} as typeof e.components[0]);
    if (!e.complexFormTypes.length) e.complexFormTypes.push(types[0] as typeof e.complexFormTypes[0]);
  });
  return {
    texts, complexForm,
    /** Every copy must have them there from now on. Develop's app loses examples of moved meanings, which are called "s" for that */
    nowIn(target: string) {
      ledger.write(target, `${word.slice(0, 8)}_late meaning`, texts.meaning);
      ledger.write(target, `${word.slice(0, 8)}_late s`, texts.example);
      ledger.write(target, `${word.slice(0, 8)}_latemeaning s`, texts['example of the meaning']);
    },
  };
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

