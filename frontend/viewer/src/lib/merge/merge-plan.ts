import type {IComplexFormComponent, IEntry, IMultiString, IRichString, ISense, IVariant} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';
import {asString} from '$project/data/writing-system-service.svelte';
import {morphTypeChangeProblem} from '$project/data/morph-type-change';
import {foldText} from '$lib/utils/text-match';
import {copy} from '$lib/entry-editor/copy';

/** Which of two different values to keep. 'both' joins them, for text where that makes sense. */
export type Keep = 'target' | 'source' | 'both';
export type MergeChoices = Readonly<Record<string, Keep>>;

export type MergeFieldId = 'lexemeForm' | 'citationForm' | 'literalMeaning' | 'note' | 'morphType' | 'gloss' | 'definition' | 'partOfSpeechId' | 'customField';

/** A place where the two hold different values, so something has to be chosen. */
export interface MergeConflict {
  key: string;
  field: MergeFieldId;
  customFieldId?: string;
  /** The meaning that both values end up in. Not set for the word's own fields. */
  senseId?: string;
  wsId?: string;
  /** Text, or the id of a part of speech or morph type. Empty: this side has nothing, but filling it in would change the headword. */
  target: string;
  source: string;
  /** What 'both' gives. Not set where two values can't be joined. */
  both?: string;
  keep: Keep;
}

export type MergeProblem = 'morphType' | 'loop';

export interface MergeCounts {
  components: number;
  complexForms: number;
  variantOf: number;
  variants: number;
  publications: number;
}

export interface MergeOptions {
  choices?: MergeChoices;
  /** Meanings to combine, by id. The first of each group is the one that stays. */
  groups?: ReadonlyDeep<string[][]>;
  /** Meanings that stay in the source word. With any of them, the source is not merged away. */
  staying?: ReadonlyDeep<string[]>;
}

export interface MergePlan {
  target: IEntry;
  /** What is left of the source word. Undefined: it is merged into the target. */
  source: IEntry | undefined;
  conflicts: MergeConflict[];
  /** Conflicts in which one of the values is lost */
  dropped: MergeConflict[];
  /** For each remaining meaning, the ids that are combined into it, itself first */
  groups: Map<string, string[]>;
  /** Links between the two words, which can't stay */
  linksBetween: number;
  /** What comes over from the source word, besides its meanings */
  added: MergeCounts;
  problem?: MergeProblem;
}

const JOINER = '; ';

function exact(text: string | undefined): string {
  return (text ?? '').normalize('NFC').trim();
}

export function isSameText(a: string, b: string): boolean {
  return exact(a) === exact(b);
}

/** Equal but for case, accents and spaces */
export function isAlmostSameText(a: string, b: string): boolean {
  const fold = (text: string) => foldText(exact(text)).replace(/\s+/g, ' ');
  return fold(a) === fold(b);
}

function parts(text: string): string[] {
  return exact(text).split(/;\s*/).filter(part => part);
}

function containsAll(text: string, other: string): boolean {
  const own = parts(text);
  return parts(other).every(part => own.includes(part));
}

function isSamePart(a: string, b: string): boolean {
  return a.toLocaleLowerCase() === b.toLocaleLowerCase();
}

/** One of each part, whatever its case, so joining twice changes nothing */
export function joinTexts(a: string, b: string): string {
  return [...parts(a), ...parts(b).filter(part => !parts(a).some(own => isSamePart(own, part)))].join(JOINER);
}

function joinRich(a: ReadonlyDeep<IRichString>, b: ReadonlyDeep<IRichString>, ws: string): IRichString {
  const [textA, textB] = [asString(a) ?? '', asString(b) ?? ''];
  // When only some of the parts are the same, the formatting can't be matched to them
  if (parts(textA).some(part => parts(textB).some(other => isSamePart(part, other)))) return {spans: [{text: joinTexts(textA, textB), ws}]};
  return copy({...a, spans: [...a.spans, {text: JOINER, ws}, ...b.spans]});
}

export function isAudio(wsId: string): boolean {
  return /-Zxxx-x-.*audio/i.test(wsId);
}

/** Folds the source's values into a copy of the target and notes where a choice was needed. */
class Merger {
  readonly conflicts: MergeConflict[] = [];
  constructor(private choices: MergeChoices) {}

  /** Returns the chosen side */
  choose(conflict: Omit<MergeConflict, 'keep'>, byDefault: Keep): Keep {
    const chosen = this.choices[conflict.key] ?? byDefault;
    const keep = chosen === 'both' && conflict.both === undefined ? byDefault : chosen;
    this.conflicts.push({...conflict, keep});
    return keep;
  }

  text<T extends string | IRichString>(
    into: Record<string, T>, from: ReadonlyDeep<Record<string, T>> | undefined,
    where: Pick<MergeConflict, 'field' | 'senseId' | 'customFieldId'> & {prefix: string; joinable: boolean},
  ): void {
    for (const [wsId, value] of Object.entries(from ?? {}) as [string, T][]) {
      const source = exact(asString(value));
      const target = exact(asString(into[wsId]));
      if (!source || source === target) continue;
      if (!target) {
        into[wsId] = copy(value) as T;
        continue;
      }
      const joinable = where.joinable && !isAudio(wsId);
      // Nothing is lost when one text already says all that the other does
      if (joinable && containsAll(target, source)) continue;
      if (joinable && containsAll(source, target)) {
        into[wsId] = copy(value) as T;
        continue;
      }
      const both = joinable ? joinTexts(target, source) : undefined;
      const {prefix, joinable: _, ...rest} = where;
      const byDefault: Keep = both === undefined || isAlmostSameText(target, source) ? 'target' : 'both';
      const keep = this.choose({key: `${prefix}|${wsId}`, wsId, target, source, both, ...rest}, byDefault);
      if (keep === 'source') into[wsId] = copy(value) as T;
      else if (keep === 'both') {
        into[wsId] = (typeof value === 'string'
          ? both
          : joinRich(into[wsId] as IRichString, value, wsId)) as T;
      }
    }
  }

  customFields(into: IEntry | ISense, from: ReadonlyDeep<IEntry | ISense>, prefix: string, senseId?: string): void {
    // Undefined means "not known" (backend/FwLite/AGENTS.md), so it is never turned into an empty map
    if (!from.customFields) return;
    into.customFields ??= {texts: {}};
    for (const [customFieldId, texts] of Object.entries(from.customFields.texts)) {
      this.text(into.customFields.texts[customFieldId] ??= {}, texts, {
        prefix: `${prefix}|custom:${customFieldId}`, field: 'customField', customFieldId, senseId, joinable: true,
      });
    }
  }

  sense(into: ISense, from: ReadonlyDeep<ISense>): void {
    const prefix = `sense:${from.id}`;
    const senseId = into.id;
    this.text(into.gloss, from.gloss, {prefix: `${prefix}|gloss`, field: 'gloss', senseId, joinable: true});
    this.text(into.definition, from.definition, {prefix: `${prefix}|definition`, field: 'definition', senseId, joinable: true});
    if (from.partOfSpeechId && from.partOfSpeechId !== into.partOfSpeechId) {
      const keep = into.partOfSpeechId
        ? this.choose({key: `${prefix}|partOfSpeechId`, field: 'partOfSpeechId', senseId, target: into.partOfSpeechId, source: from.partOfSpeechId}, 'target')
        : 'source';
      if (keep === 'source') {
        into.partOfSpeechId = from.partOfSpeechId;
        into.partOfSpeech = from.partOfSpeech && copy(from.partOfSpeech);
      }
    }
    addMissing(into.semanticDomains, copy(from.semanticDomains) as ISense['semanticDomains'], domain => domain.id);
    into.exampleSentences.push(...from.exampleSentences.map(example => ({...copy(example), senseId})));
    addMissing(into.pictures, copy(from.pictures) as ISense['pictures'], picture => picture.id);
    this.customFields(into, from, prefix, senseId);
  }
}

const complexFormKey = (link: IComplexFormComponent) => `${link.complexFormEntryId}|${link.componentSenseId ?? ''}`;
const variantKey = (link: IVariant) => `${link.variantEntryId}|${link.mainSenseId ?? ''}`;

function unique<T>(items: T[], key: (item: T) => string): T[] {
  const result: T[] = [];
  addMissing(result, items, key);
  return result;
}

function addMissing<T>(into: T[], from: readonly T[], key: (item: T) => string): number {
  const known = new Set(into.map(key));
  const missing = from.filter(item => !known.has(key(item)) && known.add(key(item)));
  into.push(...missing);
  return missing.length;
}

/** The headword of each writing system: what the word is listed under */
function headword(entry: ReadonlyDeep<IEntry>, wsId: string): string {
  return exact(entry.citationForm[wsId]) || exact(entry.lexemeForm[wsId]);
}

/** Groups by the first id. Ids that don't exist (any more) and groups of one are left out. */
function normalizeGroups(groups: ReadonlyDeep<string[][]>, exists: (id: string) => boolean): string[][] {
  const used = new Set<string>();
  return groups
    .map(group => group.filter(id => {
      if (used.has(id) || !exists(id)) return false;
      used.add(id);
      return true;
    }))
    .filter(group => group.length > 1);
}

/**
 * What merging `source` into `target` gives. Pure, so a screen can show the result before anything is saved.
 * Text is never lost without a conflict that says so.
 */
export function planMerge(target: ReadonlyDeep<IEntry>, source: ReadonlyDeep<IEntry>, options: MergeOptions = {}): MergePlan {
  if (target.id === source.id) throw new Error('An entry can not be merged into itself');
  const {choices = {}, groups = [], staying = []} = options;
  const merger = new Merger(choices);
  const result = copy(target) as IEntry;
  const isMerge = !source.senses.some(sense => staying.includes(sense.id));
  const added: MergeCounts = {components: 0, complexForms: 0, variantOf: 0, variants: 0, publications: 0};
  let linksBetween = 0;
  let problem: MergeProblem | undefined;

  if (isMerge) {
    if (morphTypeChangeProblem({morphType: source.morphType, components: []}, target.morphType)) problem = 'morphType';
    else if (source.morphType !== target.morphType) {
      const canChange = !morphTypeChangeProblem(target as IEntry, source.morphType);
      const conflict = {key: 'entry|morphType', field: 'morphType' as const, target: target.morphType, source: source.morphType};
      if (canChange && merger.choose(conflict, 'target') === 'source') result.morphType = source.morphType;
    }
    mergeForms(merger, result, target, source);
    merger.text(result.literalMeaning, source.literalMeaning, {prefix: 'entry|literalMeaning', field: 'literalMeaning', joinable: true});
    merger.text(result.note, source.note, {prefix: 'entry|note', field: 'note', joinable: true});
    merger.customFields(result, source, 'entry');
    added.publications = addMissing(result.publishIn, copy(source.publishIn) as IEntry['publishIn'], publication => publication.id);
    addMissing(result.complexFormTypes, copy(source.complexFormTypes) as IEntry['complexFormTypes'], type => type.id);
    linksBetween = mergeLinks(result, source, added);
    // Also a circle: a word that is a part of the one and has the other as a part
    const below = new Set([...result.components.map(c => c.componentEntryId), ...result.variantOf.map(v => v.mainEntryId)]);
    if ([...result.complexForms.map(c => c.complexFormEntryId), ...result.variants.map(v => v.variantEntryId)].some(id => below.has(id))) problem ??= 'loop';
  }

  const all = new Map([...target.senses, ...source.senses].map(sense => [sense.id, sense]));
  const combined = normalizeGroups(groups, id => all.has(id));
  const top = new Map(combined.flatMap(group => group.map(id => [id, group[0]] as const)));
  const remaining = new Map<string, string[]>();
  const followSense = (id: string | undefined) => id && (top.get(id) ?? id);
  // A group is where its first meaning is, so it stays only if that one does
  const isStaying = (id: string) => staying.includes(id) && source.senses.some(sense => sense.id === id);
  const buildSenses = (senses: ReadonlyDeep<ISense[]>, entryId: string) => senses
    .filter(sense => (top.get(sense.id) ?? sense.id) === sense.id)
    .map(sense => {
      const into = {...copy(sense), entryId};
      const group = combined.find(([first]) => first === sense.id) ?? [sense.id];
      for (const id of group.slice(1)) merger.sense(into, all.get(id)!);
      remaining.set(sense.id, group);
      return into;
    });
  result.senses = buildSenses([...target.senses, ...source.senses.filter(sense => !isStaying(sense.id))], target.id);
  // Links to a meaning that was combined into another one follow it
  result.complexForms = unique(result.complexForms.map(link => ({...link, componentSenseId: followSense(link.componentSenseId)})), complexFormKey);
  result.variants = unique(result.variants.map(link => ({...link, mainSenseId: followSense(link.mainSenseId)})), variantKey);
  const rest = isMerge ? undefined : {...copy(source), senses: buildSenses(source.senses.filter(sense => isStaying(sense.id)), source.id)};

  return {
    target: result,
    source: rest,
    conflicts: merger.conflicts,
    dropped: merger.conflicts.filter(({keep, target: own, source: other}) => (keep === 'target' && other) || (keep === 'source' && own)),
    groups: remaining,
    linksBetween,
    added,
    problem,
  };
}

function mergeForms(merger: Merger, result: IEntry, target: ReadonlyDeep<IEntry>, source: ReadonlyDeep<IEntry>): void {
  merger.text(result.lexemeForm, source.lexemeForm, {prefix: 'entry|lexemeForm', field: 'lexemeForm', joinable: false});
  const citation: IMultiString = {...source.citationForm};
  for (const [wsId, value] of Object.entries(citation)) {
    // A blank citation form is not a gap: filling it in would change what the word is listed under
    if (!exact(value) || exact(target.citationForm[wsId]) || !headword(target, wsId) || isSameText(value, headword(target, wsId))) continue;
    delete citation[wsId];
    const conflict = {key: `entry|citationForm|${wsId}`, field: 'citationForm' as const, wsId, target: '', source: exact(value)};
    if (merger.choose(conflict, 'target') === 'source') result.citationForm[wsId] = value;
  }
  merger.text(result.citationForm, citation, {prefix: 'entry|citationForm', field: 'citationForm', joinable: false});
}

/** Points the source's links to the target. Returns how many joined the two and are gone. */
function mergeLinks(result: IEntry, source: ReadonlyDeep<IEntry>, added: MergeCounts): number {
  const {id} = result;
  const {components, complexForms, variantOf, variants} = copy(source) as IEntry;
  let between = 0;
  function take<T>(own: T[], others: T[], otherEnd: (link: T) => string, repoint: (link: T) => T, key: (link: T) => string): [T[], number] {
    const kept = own.filter(link => otherEnd(link) !== source.id);
    between += own.length - kept.length;
    const moved = others.filter(link => otherEnd(link) !== id).map(repoint);
    return [kept, addMissing(kept, moved, key)];
  }
  [result.components, added.components] = take(result.components, components, c => c.componentEntryId,
    c => ({...c, complexFormEntryId: id}), c => `${c.componentEntryId}|${c.componentSenseId ?? ''}`);
  [result.complexForms, added.complexForms] = take(result.complexForms, complexForms, c => c.complexFormEntryId,
    c => ({...c, componentEntryId: id}), complexFormKey);
  [result.variantOf, added.variantOf] = take(result.variantOf, variantOf, v => v.mainEntryId,
    v => ({...v, variantEntryId: id}), v => `${v.mainEntryId}|${v.mainSenseId ?? ''}`);
  [result.variants, added.variants] = take(result.variants, variants, v => v.variantEntryId,
    v => ({...v, mainEntryId: id}), variantKey);
  return between;
}

function filledFields(entry: ReadonlyDeep<IEntry>): number {
  const texts = [entry.lexemeForm, entry.citationForm, entry.note, entry.literalMeaning] as Record<string, string | IRichString>[];
  return texts.flatMap(text => Object.values(text ?? {})).filter(value => exact(asString(value))).length
    + entry.components.length + entry.complexForms.length + entry.variants.length + entry.publishIn.length;
}

/**
 * Whether `a` should stay when these two are merged. Doesn't depend on which one the user started from, so that two people
 * who merge the same words offline usually do it the same way round.
 */
export function shouldStay(a: ReadonlyDeep<IEntry>, b: ReadonlyDeep<IEntry>): boolean {
  const order = [
    b.senses.length - a.senses.length,
    filledFields(b) - filledFields(a),
    (a.homographNumber || Infinity) === (b.homographNumber || Infinity) ? 0 : (a.homographNumber || Infinity) - (b.homographNumber || Infinity),
  ].find(difference => difference !== 0);
  return order === undefined ? a.id < b.id : order < 0;
}

/** The same gloss in some language, and no two different parts of speech */
export function looksLikeSameMeaning(a: ReadonlyDeep<ISense>, b: ReadonlyDeep<ISense>): boolean {
  if (a.partOfSpeechId && b.partOfSpeechId && a.partOfSpeechId !== b.partOfSpeechId) return false;
  return Object.entries(a.gloss).some(([wsId, gloss]) => {
    const other = b.gloss[wsId];
    return !!exact(gloss) && !!exact(other) && !isAudio(wsId)
      && parts(gloss).some(part => parts(other).some(otherPart => isAlmostSameText(part, otherPart)));
  });
}

/**
 * The groups after the two words swap places: the same meanings stay together, and the one that stays
 * is a meaning of the new target again.
 */
export function swapGroups(groups: ReadonlyDeep<string[][]>, newTarget: ReadonlyDeep<IEntry>): string[][] {
  const own = new Set(newTarget.senses.map(sense => sense.id));
  return groups.map(group => [...group.filter(id => own.has(id)), ...group.filter(id => !own.has(id))]);
}

export function swapChoices(choices: MergeChoices): MergeChoices {
  const swapped: Record<Keep, Keep> = {target: 'source', source: 'target', both: 'both'};
  // A meaning's choices are kept by the meaning that goes, which may be the other one now
  return Object.fromEntries(Object.entries(choices).filter(([key]) => key.startsWith('entry|')).map(([key, keep]) => [key, swapped[keep]]));
}
