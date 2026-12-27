import type {IEntry} from '$lib/dotnet-types';
import {copy} from '$lib/entry-editor/copy';
import {planMerge} from '$lib/merge/merge-plan';

export interface DemoMerge {
  intoId: string;
  /** The words that the merge changed or took away, as they were */
  before: IEntry[];
  /** The ones that are left */
  after: IEntry[];
}

/** What the backend does with a merge: it moves the lists and links itself, and takes only texts, the morph type and parts of speech from `result`. */
export function mergeDemoEntries(entries: IEntry[], sourceId: string, targetId: string, result: IEntry, combinedSenses: Record<string, string>): DemoMerge {
  const source = entries.find(e => e.id === sourceId);
  const target = entries.find(e => e.id === targetId);
  if (!source || !target) throw new Error('One of the entries no longer exists');
  const groups = [...new Set(Object.values(combinedSenses))].map(into => [into, ...Object.keys(combinedSenses).filter(id => combinedSenses[id] === into)]);
  const merged = planMerge(target, source, {groups}).result;
  const {lexemeForm, citationForm, literalMeaning, note, morphType, customFields} = copy(result) as IEntry;
  Object.assign(merged, {lexemeForm, citationForm, literalMeaning, note, morphType, customFields});
  for (const sense of merged.senses) {
    const chosen = result.senses.find(s => s.id === sense.id);
    if (!chosen) continue;
    const {gloss, definition, partOfSpeech, partOfSpeechId, customFields} = copy(chosen);
    Object.assign(sense, {gloss, definition, partOfSpeech, partOfSpeechId, customFields});
  }

  const linked = entries.filter(e => e.id !== sourceId && e.id !== targetId && linkedIds(e).some(id => id === sourceId));
  return {
    intoId: targetId,
    before: copy([source, target, ...linked]),
    after: [merged, ...linked.map(entry => repoint(entry, sourceId, targetId, combinedSenses))],
  };
}

function linkedIds(entry: IEntry): string[] {
  return [
    ...entry.components.map(c => c.componentEntryId), ...entry.complexForms.map(c => c.complexFormEntryId),
    ...entry.variantOf.map(v => v.mainEntryId), ...entry.variants.map(v => v.variantEntryId),
  ];
}

function repoint(entry: IEntry, from: string, to: string, combinedSenses: Record<string, string>): IEntry {
  const id = (value: string) => value === from ? to : value;
  const sense = (value: string | undefined) => value && (combinedSenses[value] ?? value);
  const once = <T>(links: T[], key: (link: T) => string) => [...new Map(links.map(link => [key(link), link])).values()];
  const components = (links: IEntry['components']) => once(
    links.map(c => ({...c, complexFormEntryId: id(c.complexFormEntryId), componentEntryId: id(c.componentEntryId), componentSenseId: sense(c.componentSenseId)})),
    c => `${c.complexFormEntryId}|${c.componentEntryId}|${c.componentSenseId}`);
  const variants = (links: IEntry['variants']) => once(
    links.map(v => ({...v, variantEntryId: id(v.variantEntryId), mainEntryId: id(v.mainEntryId), mainSenseId: sense(v.mainSenseId)})),
    v => `${v.variantEntryId}|${v.mainEntryId}|${v.mainSenseId}`);
  return {
    ...entry,
    components: components(entry.components),
    complexForms: components(entry.complexForms),
    variantOf: variants(entry.variantOf),
    variants: variants(entry.variants),
  };
}
