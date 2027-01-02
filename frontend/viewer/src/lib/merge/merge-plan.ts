import {MorphTypeKind, type IComplexFormComponent, type ICustomFieldDefinition, type IEntry, type IMultiString, type IRichString, type ISense, type IVariant} from '$lib/dotnet-types';
import type {IRichMultiString} from '$lib/dotnet-types/i-multi-string';
import type {ReadonlyDeep} from 'type-fest';
import {asString} from '$project/data/writing-system-service.svelte';
import {isSingleText, isTextField} from '$project/data/custom-fields';
import {AFFIXES} from '$project/data/morph-type-groups';
import {isAudioWs} from '$lib/utils/media-filename';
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
  /** The meaning that both values end up in. Not set for the word's own fields. */
  senseId?: string;
  wsId?: string;
  /** Which one, for the field 'customField' */
  customFieldId?: string;
  /** The writing system of the source's text, where that can be another one */
  sourceWsId?: string;
  /** Text, or the id of a part of speech or morph type. Empty: this side has nothing, but filling it in would change the headword. */
  target: string;
  source: string;
  /** What 'both' gives. Not set where two values can't be joined. */
  both?: string;
  keep: Keep;
}

/** The text itself is kept, but the other word had it without this formatting, or with another */
export interface LostFormatting extends Pick<MergeConflict, 'field' | 'senseId' | 'customFieldId'> {
  key: string;
  wsId: string;
  text: string;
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
  /** The custom fields of the project */
  customFields?: readonly ICustomFieldDefinition[];
  /** The writing system that FieldWorks compares lexeme forms in. Only for projects where it merges the words: there the other form becomes an allomorph. */
  headwordWsId?: string;
}

export interface MergePlan {
  /** The word as it will be */
  result: IEntry;
  conflicts: MergeConflict[];
  /** Conflicts in which one of the values is lost */
  dropped: MergeConflict[];
  /** Conflicts in which the other lexeme form stays as an allomorph */
  keptAsAllomorph: MergeConflict[];
  lostFormatting: LostFormatting[];
  /** For each remaining meaning, the ids that are combined into it, itself first */
  groups: Map<string, string[]>;
  /** Links between the two words, which can't stay */
  linksBetween: number;
  /** What comes over from the source word, besides its meanings */
  added: MergeCounts;
  notShown: FieldsNotShown;
  problem?: MergeProblem;
}

/** Custom fields that only FieldWorks has the values of, so nobody can tell here whether the two have any */
export interface FieldsNotShown {
  /** The values of both stay */
  joined: ICustomFieldDefinition[];
  /** For one value, for example a date. If both have one, that of the target stays */
  single: ICustomFieldDefinition[];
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

function missingParts<T>(own: string, others: T[], textOf: (part: T) => string): T[] {
  const known = parts(own);
  return others.filter(part => {
    if (known.some(text => isSamePart(text, textOf(part)))) return false;
    known.push(textOf(part));
    return true;
  });
}

function joinerAfter(text: string): string {
  return /;\s*$/.test(text) ? ' ' : JOINER;
}

/** `a` as it is, and the parts of `b` that it doesn't have yet, whatever their case. So joining twice changes nothing. */
export function joinTexts(a: string, b: string): string {
  return missingParts(a, parts(b), part => part).reduce((text, part) => text + joinerAfter(text) + part, a);
}

function plain(text: ReadonlyDeep<IRichString>): string {
  return asString(text) ?? '';
}

/** Like `parts`, with the formatting */
function richParts(text: ReadonlyDeep<IRichString>): IRichString[] {
  const result: IRichString[] = [{spans: []}];
  for (const span of copy(text).spans as IRichString['spans']) {
    span.text.split(/;\s*/).forEach((piece, i) => {
      if (i > 0) result.push({spans: []});
      const {spans} = result[result.length - 1];
      const trimmed = spans.length ? piece : piece.trimStart();
      if (trimmed) spans.push({...span, text: trimmed});
    });
  }
  return result.filter(part => plain(part).trim());
}

function joinRich(a: ReadonlyDeep<IRichString>, b: ReadonlyDeep<IRichString>, ws: string): IRichString {
  const result = copy(a) as IRichString;
  for (const part of missingParts(plain(a), richParts(b), text => exact(plain(text)))) {
    result.spans.push({text: joinerAfter(plain(result)), ws}, ...part.spans);
  }
  return result;
}

function hasFormatting(text: string | ReadonlyDeep<IRichString>): boolean {
  return typeof text !== 'string' && text.spans.some(span => span.ws !== text.spans[0].ws || Object.entries(span).some(([key, value]) => key !== 'text' && key !== 'ws' && value != null));
}

/** Each part that isn't plain, with its formatting in a form that can be compared */
function formattedParts(text: string | ReadonlyDeep<IRichString> | undefined): {text: string, formatting: string}[] {
  if (!text || typeof text === 'string') return [];
  return richParts(text).filter(hasFormatting).map(part => {
    const spans: [text: string, style: string][] = [];
    for (const {text, ...style} of part.spans) {
      const formatted = JSON.stringify(Object.entries(style).filter(([, value]) => value != null).sort(([a], [b]) => a < b ? -1 : 1));
      const last = spans.at(-1);
      if (last?.[1] === formatted) last[0] += text;
      else spans.push([text, formatted]);
    }
    return {text: exact(plain(part)), formatting: JSON.stringify(spans).toLocaleLowerCase()};
  });
}

/** Folds the source's values into a copy of the target and notes where a choice was needed. */
class Merger {
  readonly conflicts: MergeConflict[] = [];
  readonly lostFormatting: LostFormatting[] = [];
  constructor(private choices: MergeChoices, private singleTextFields: ReadonlySet<string>) {}

  hasChoice(key: string): boolean {
    return key in this.choices;
  }

  /** Returns the chosen side */
  choose(conflict: Omit<MergeConflict, 'keep'>, byDefault: Keep): Keep {
    const chosen = this.choices[conflict.key] ?? byDefault;
    const keep = chosen === 'both' && conflict.both === undefined ? byDefault : chosen;
    this.conflicts.push({...conflict, keep});
    return keep;
  }

  text<T extends string | IRichString>(
    into: Record<string, T>, from: ReadonlyDeep<Record<string, T>> | undefined,
    where: Pick<MergeConflict, 'field' | 'senseId' | 'customFieldId' | 'sourceWsId'> & {prefix: string; key?: string; joinable: boolean},
  ): void {
    const before = {...into};
    this.#mergeText(into, from, where);
    const {field, senseId, customFieldId} = where;
    for (const [wsId, value] of Object.entries(from ?? {}) as [string, T][]) {
      const key = where.key ?? `${where.prefix}|${wsId}`;
      const keep = this.conflicts.find(conflict => conflict.key === key)?.keep;
      const kept = formattedParts(into[wsId]).map(part => part.formatting);
      // A whole text that goes is a conflict already
      const parts = [...keep === 'source' ? [] : formattedParts(before[wsId]), ...keep === 'target' ? [] : formattedParts(value)];
      const lost = parts.filter(part => !kept.includes(part.formatting)).map(part => part.text);
      if (lost.length) this.lostFormatting.push({key, field, senseId, customFieldId, wsId, text: [...new Set(lost)].join(JOINER)});
    }
  }

  #mergeText<T extends string | IRichString>(
    into: Record<string, T>, from: ReadonlyDeep<Record<string, T>> | undefined,
    where: Pick<MergeConflict, 'field' | 'senseId' | 'customFieldId' | 'sourceWsId'> & {prefix: string; key?: string; joinable: boolean},
  ): void {
    for (const [wsId, value] of Object.entries(from ?? {}) as [string, T][]) {
      const source = exact(asString(value));
      const target = exact(asString(into[wsId]));
      if (!source) continue;
      if (source === target && (hasFormatting(into[wsId]) || !hasFormatting(value))) continue;
      if (!target || source === target) {
        into[wsId] = copy(value) as T;
        continue;
      }
      const {prefix, key = `${prefix}|${wsId}`, joinable, ...rest} = where;
      // Text that isn't a name can be joined, and nothing is lost when one already says all that the other does
      const canJoin = joinable && !isAudioWs(wsId);
      const hasAll = canJoin && containsAll(target, source);
      if (hasAll || (canJoin && containsAll(source, target))) {
        const [longer, shorter] = hasAll ? [into[wsId], value] : [value, into[wsId]];
        const formatted = hasFormatting(shorter) && !hasFormatting(longer) ? joinRich(shorter as IRichString, longer as IRichString, wsId) : undefined;
        // Without the parts that differ only in case
        into[wsId] = (formatted && containsAll(plain(formatted), exact(asString(longer))) ? formatted : copy(longer)) as T;
        continue;
      }
      const joined = joinTexts(target, source);
      const both = canJoin && joined !== target ? joined : undefined;
      const byDefault: Keep = both === undefined || isAlmostSameText(target, source) ? 'target' : 'both';
      const keep = this.choose({key, wsId, target, source, both, ...rest}, byDefault);
      if (keep === 'source') into[wsId] = copy(value) as T;
      else if (keep === 'both') {
        into[wsId] = (typeof value === 'string'
          ? both
          : joinRich(into[wsId] as IRichString, value, wsId)) as T;
      }
    }
  }

  customTexts(into: Pick<ISense, 'customFields'>, from: ReadonlyDeep<Pick<ISense, 'customFields'>>, prefix: string, senseId?: string): void {
    if (!from.customFields) return;
    into.customFields ??= {texts: {}};
    const own = into.customFields.texts;
    for (const [customFieldId, texts] of Object.entries(from.customFields.texts)) {
      const where = {field: 'customField', customFieldId, senseId, prefix: `${prefix}|custom:${customFieldId}`} as const;
      if (this.singleTextFields.has(customFieldId)) own[customFieldId] = this.singleText(own[customFieldId] ?? {}, texts, where);
      else this.text(own[customFieldId] ??= {}, texts, {...where, joinable: true});
      if (!Object.keys(own[customFieldId]).length) delete own[customFieldId];
    }
  }

  /** There is room for only one text, whatever its language */
  private singleText(
    own: IRichMultiString, from: ReadonlyDeep<IRichMultiString>, where: Pick<MergeConflict, 'field' | 'senseId' | 'customFieldId'> & {prefix: string},
  ): IRichMultiString {
    const other = Object.entries(from).find(([, text]) => exact(asString(text)));
    const mine = Object.entries(own).find(([, text]) => exact(asString(text)));
    if (!other) return own;
    const [sourceWsId, sourceText] = other;
    if (!mine) return {[sourceWsId]: copy(sourceText)};
    const [wsId, text] = mine;
    const isRecording = isAudioWs(wsId);
    if (!isRecording && !isAudioWs(sourceWsId)) {
      const joined = {[wsId]: text};
      this.text(joined, {[wsId]: sourceText}, {...where, sourceWsId, key: where.prefix, joinable: true});
      // It is in the language of its first part, as the backend has it
      return {[joined[wsId].spans.find(span => span.text)?.ws ?? wsId]: joined[wsId]};
    }
    const [target, source] = [exact(asString(text)), exact(asString(sourceText))];
    if (target === source) return own;
    const {prefix, ...rest} = where;
    // The file of a recording is still there without it, but a text would be gone
    const byDefault = isRecording && !isAudioWs(sourceWsId) ? 'source' : 'target';
    const keep = this.choose({key: prefix, wsId, sourceWsId, target, source, both: undefined, ...rest}, byDefault);
    return keep === 'source' ? {[sourceWsId]: copy(sourceText)} : own;
  }

  sense(into: ISense, from: ReadonlyDeep<ISense>): void {
    const prefix = `sense:${from.id}`;
    const senseId = into.id;
    this.text(into.gloss, from.gloss, {prefix: `${prefix}|gloss`, field: 'gloss', senseId, joinable: true});
    this.text(into.definition, from.definition, {prefix: `${prefix}|definition`, field: 'definition', senseId, joinable: true});
    this.customTexts(into, from, prefix, senseId);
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
  const {choices = {}, groups = [], customFields = [], headwordWsId} = options;
  const merger = new Merger(choices, new Set(customFields.filter(isSingleText).map(({id}) => id)));
  const result = copy(target) as IEntry;
  const added: MergeCounts = {components: 0, complexForms: 0, variantOf: 0, variants: 0, publications: 0};
  let problem: MergeProblem | undefined;

  if (AFFIXES.includes(source.morphType) !== AFFIXES.includes(target.morphType)) problem = 'morphType';
  else if (target.morphType === MorphTypeKind.Unknown) result.morphType = source.morphType;
  else if (source.morphType !== target.morphType && source.morphType !== MorphTypeKind.Unknown) {
    const keep = merger.choose({key: 'entry|morphType', field: 'morphType', target: target.morphType, source: source.morphType}, 'target');
    if (keep === 'source') result.morphType = source.morphType;
  }
  mergeForms(merger, result, target, source);
  merger.text(result.literalMeaning, source.literalMeaning, {prefix: 'entry|literalMeaning', field: 'literalMeaning', joinable: true});
  merger.text(result.note, source.note, {prefix: 'entry|note', field: 'note', joinable: true});
  merger.customTexts(result, source, 'entry');
  added.publications = addMissing(result.publishIn, copy(source.publishIn) as IEntry['publishIn'], publication => publication.id);
  addMissing(result.complexFormTypes, copy(source.complexFormTypes) as IEntry['complexFormTypes'], type => type.id);
  const linksBetween = mergeLinks(result, source, added);
  // Also a circle: a word that is a part of the one and has the other as a part
  const below = new Set([...result.components.map(c => c.componentEntryId), ...result.variantOf.map(v => v.mainEntryId)]);
  if ([...result.complexForms.map(c => c.complexFormEntryId), ...result.variants.map(v => v.variantEntryId)].some(id => below.has(id))) problem ??= 'loop';

  const all = new Map([...target.senses, ...source.senses].map(sense => [sense.id, sense]));
  const combined = normalizeGroups(groups, id => all.has(id));
  const top = new Map(combined.flatMap(group => group.map(id => [id, group[0]] as const)));
  const remaining = new Map<string, string[]>();
  const followSense = (id: string | undefined) => id && (top.get(id) ?? id);
  // A meaning that gets one it was below takes the place of that, as in FieldWorks
  const parentOf = (sense: ReadonlyDeep<ISense>) => {
    let parentId = sense.parentSenseId;
    const above = new Set<string>();
    for (let id = parentId; id && !above.has(id); id = all.get(id)?.parentSenseId) {
      above.add(id);
      if (followSense(id) === sense.id) parentId = all.get(id)?.parentSenseId;
    }
    return followSense(parentId);
  };
  result.senses = [...all.values()]
    .filter(sense => (top.get(sense.id) ?? sense.id) === sense.id)
    .map(sense => {
      const into = {...copy(sense), entryId: target.id, parentSenseId: parentOf(sense)};
      const group = combined.find(([first]) => first === sense.id) ?? [sense.id];
      for (const id of group.slice(1)) merger.sense(into, all.get(id)!);
      remaining.set(sense.id, group);
      return into;
    });
  result.senses = belowTheirParents(result.senses);
  // Links to a meaning that was combined into another one follow it
  result.complexForms = unique(result.complexForms.map(link => ({...link, componentSenseId: followSense(link.componentSenseId)})), complexFormKey);
  result.variants = unique(result.variants.map(link => ({...link, mainSenseId: followSense(link.mainSenseId)})), variantKey);

  const notChosen = merger.conflicts.filter(({keep, target: own, source: other}) => (keep === 'target' && other) || (keep === 'source' && own));
  // FieldWorks keeps the one form object as it is, and writes all that was chosen into the other
  const headword = merger.conflicts.find(({field, wsId}) => field === 'lexemeForm' && wsId === headwordWsId);
  // Not said of a recording: it goes if the word has the same allomorph already, with a recording of its own
  const staysAsAllomorph = ({field, keep, wsId}: MergeConflict) => field === 'lexemeForm' && keep === headword?.keep && !(wsId && isAudioWs(wsId));

  return {
    result,
    conflicts: merger.conflicts,
    dropped: notChosen.filter(conflict => !staysAsAllomorph(conflict)),
    keptAsAllomorph: notChosen.filter(staysAsAllomorph),
    lostFormatting: merger.lostFormatting,
    groups: remaining,
    linksBetween,
    added,
    notShown: fieldsNotShown(customFields, combined.length > 0),
    problem,
  };
}

/** In the order of FieldWorks: subsenses directly follow the sense that they are in */
function belowTheirParents(senses: ISense[]): ISense[] {
  const ids = new Set(senses.map(({id}) => id));
  const withSubsenses = (sense: ISense): ISense[] => [sense, ...senses.filter(({parentSenseId}) => parentSenseId === sense.id).flatMap(withSubsenses)];
  const sorted = senses.filter(({parentSenseId}) => !parentSenseId || !ids.has(parentSenseId)).flatMap(withSubsenses);
  // Without one that is above itself
  return sorted.length === senses.length ? sorted : senses;
}

function fieldsNotShown(fields: readonly ICustomFieldDefinition[], combinesMeanings: boolean): FieldsNotShown {
  const merged = fields.filter(field => (field.class === 'LexEntry' || (combinesMeanings && field.class === 'LexSense')) && !(isTextField(field) && field.valuesAreSynced));
  // Texts are joined, and lists and paragraphs (RC, RS, OA, OC, OS) added to those of the target
  const isJoined = (field: ICustomFieldDefinition) => isTextField(field) || /^(R[CS]|O[ACS])$/.test(field.type);
  return {joined: merged.filter(isJoined), single: merged.filter(field => !isJoined(field))};
}

/** The arguments of MergeEntries. It moves the links and lists itself, so the word is sent with its own ones. */
export function mergeRequest(plan: MergePlan, target: ReadonlyDeep<IEntry>): {result: IEntry; combinedSenses: Record<string, string>} {
  const {components, complexForms, variantOf, variants, publishIn, complexFormTypes} = copy(target) as IEntry;
  return {
    result: {...plan.result, components, complexForms, variantOf, variants, publishIn, complexFormTypes},
    combinedSenses: Object.fromEntries([...plan.groups].flatMap(([into, group]) => group.slice(1).map(id => [id, into]))),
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
  // Someone chose between this one and blank before the words swapped places, so blank stays a choice
  for (const [wsId, value] of Object.entries(target.citationForm)) {
    const key = `entry|citationForm|${wsId}`;
    if (!exact(value) || exact(source.citationForm[wsId]) || !merger.hasChoice(key)) continue;
    if (merger.choose({key, field: 'citationForm', wsId, target: exact(value), source: ''}, 'target') === 'source') delete result.citationForm[wsId];
  }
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

function hasText(value: string | ReadonlyDeep<IRichString>): boolean {
  return !!exact(asString(value));
}

function filledFields(entry: ReadonlyDeep<IEntry>): number {
  const names = [entry.lexemeForm, entry.citationForm].flatMap(text => Object.values<string>(text));
  const richTexts = [entry.note, entry.literalMeaning].flatMap(text => Object.values<ReadonlyDeep<IRichString>>(text));
  const customTexts = Object.values(entry.customFields?.texts ?? {}).flatMap(texts => Object.values<ReadonlyDeep<IRichString>>(texts));
  return names.filter(hasText).length + [...richTexts, ...customTexts].filter(hasText).length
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
    return !!exact(gloss) && !!exact(other) && !isAudioWs(wsId)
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

/** The same values stay chosen. Only for groups of more than two meanings, their choices start again. */
export function swapChoices(choices: MergeChoices, groups: ReadonlyDeep<string[][]>, newGroups: ReadonlyDeep<string[][]>): MergeChoices {
  const swapped: Record<Keep, Keep> = {target: 'source', source: 'target', both: 'both'};
  return Object.fromEntries(Object.entries(choices).flatMap(([key, keep]): [string, Keep][] => {
    if (key.startsWith('entry|')) return [[key, swapped[keep]]];
    // A meaning's choices are kept by the meaning that goes
    const id = key.slice('sense:'.length, key.indexOf('|'));
    const index = groups.findIndex(group => group.includes(id));
    const [before, after] = [groups[index] ?? [], newGroups[index] ?? []];
    if (before[0] === after[0]) return [[key, keep]];
    return before.length === 2 ? [[key.replace(id, after[1]), swapped[keep]]] : [];
  }));
}
