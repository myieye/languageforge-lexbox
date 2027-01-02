import type {IComplexFormComponent, IVariant} from '$lib/dotnet-types';
import type {IRichString} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IRichString';
import {asString} from '$project/data';
import {variantKey} from './variant-links';

type Item = {id: string};
export type Edit<T> = {before: T; after: T};
export type Conflict = {
  /** What was typed; empty for e.g. a new order. */
  texts: string[];
  deleted: boolean;
};

/**
 * Redoes the edit that turned `before` into `after` on `current`, but only where `current` still is as it was before.
 * What is left out is returned as conflicts.
 */
export function mergeEdit<T>(before: T, after: T, current: T): {merged: T; conflicts: Conflict[]} {
  const conflicts: Conflict[] = [];
  return {merged: merge(before, after, current, conflicts) as T, conflicts};
}

/**
 * Redoes edits that were made one after the other, of which any may be in `current` already.
 * Conflicts are only what is missing from the final result of edits that build on each other.
 */
export function mergeEdits<T>(edits: Edit<T>[], current: T): {merged: T; conflicts: Conflict[]} {
  const merged = edits.reduce((result, {before, after}) => mergeEdit(before, after, result).merged, current);
  const joined = joinEdits(edits);
  return {
    merged,
    conflicts: joined.flatMap(({before, after}, i) => {
      // What the user replaced or deleted later isn't missing
      const wanted = joined.slice(i + 1).reduce((result, later) => mergeEdit(later.before, later.after, result).merged, after);
      return mergeEdit(before, wanted, merged).conflicts;
    }),
  };
}

/** What `current` was without these edits, where nothing changed it since. They can be in any order. */
export function undoEdits<T>(edits: Edit<T>[], current: T): T {
  return edits.reduce((result) => edits.reduceRight((r, {before, after}) => mergeEdit(after, before, r).merged, result), current);
}

/** Not every edit builds on the one before: it may have been made where that one wasn't shown. */
function joinEdits<T>(edits: Edit<T>[]): Edit<T>[] {
  const joined: Edit<T>[] = [];
  for (const {before, after} of edits) {
    const last = joined.at(-1);
    if (last && same(last.after, before)) last.after = after;
    else joined.push({before, after});
  }
  return joined;
}

function merge(before: unknown, after: unknown, current: unknown, conflicts: Conflict[], inCustomFields = false): unknown {
  if (same(before, after) || same(current, after)) return current;
  if (same(current, before)) return after;
  if (isList(before) && isList(after) && isList(current)) return mergeLists(before, after, current, conflicts);
  if (isObject(before) && isObject(after) && isObject(current) && !(inCustomFields && changedLanguage(before, after))) {
    const keys = new Set([...Object.keys(current), ...Object.keys(before), ...Object.keys(after)]);
    return Object.fromEntries([...keys].map((key) => [key, merge(before[key], after[key], current[key], conflicts, inCustomFields || key === 'customFields')]));
  }
  conflicts.push({texts: changedTexts(before, after), deleted: false});
  return current;
}

/** Some custom fields hold only one text, in any language. Another one beside it is refused, with everything else in the edit. */
function changedLanguage(before: Record<string, unknown>, after: Record<string, unknown>): boolean {
  const [old, edited] = [Object.keys(before), Object.keys(after)];
  return old.length > 0 && edited.length > 0 && !old.some((key) => key in after)
    && [...Object.values(before), ...Object.values(after)].every(isRichString);
}

function mergeLists(before: Item[], after: Item[], current: Item[], conflicts: Conflict[]): Item[] {
  const merged = current
    .filter((item) => find(after, item) || !same(item, find(before, item)))
    .map((item) => {
      if (find(before, item) && !find(after, item)) conflicts.push({texts: [], deleted: false});
      return item;
    })
    .map((item) => {
      const [old, edited] = [find(before, item), find(after, item)];
      if (!edited) return item;
      if (old) return merge(old, edited, item, conflicts) as Item;
      // Its addition arrived before, so what is missing or different now was changed since
      const texts = changedTexts(item, edited);
      if (texts.length) conflicts.push({texts, deleted: false});
      return item;
    });
  after.forEach((item, i) => {
    if (find(current, item)) return;
    const old = find(before, item);
    if (!old) merged.splice(i, 0, item);
    else if (!same(old, item)) conflicts.push({texts: changedTexts(old, item), deleted: true});
  });

  const wasReordered = order(before, after) !== order(after, before);
  if (wasReordered && order(before, current) === order(current, before)) {
    // What only `current` has stays where it is, the rest takes the other places in the new order
    const positions = after.map(idOf);
    const reordered = merged.filter((item) => find(after, item)).sort((a, b) => positions.indexOf(idOf(a)) - positions.indexOf(idOf(b)));
    return merged.map((item) => (find(after, item) ? reordered.shift()! : item));
  }
  if (wasReordered && order(after, current) !== order(current, after)) conflicts.push({texts: [], deleted: false});
  return merged;
}

/**
 * What an edit is compared with once `current` was loaded while something was being typed: `current`, but where `shown`
 * differs from it, so where it was typed, what was there `before` the typing.
 */
export function keepStart<T>(before: T, shown: T, current: T): T {
  return startOf(before, shown, current) as T;
}

function startOf(before: unknown, shown: unknown, current: unknown): unknown {
  if (same(shown, current)) return current;
  if (isList(before) && isList(shown) && isList(current)) {
    return current.map((item) => {
      const [old, onScreen] = [find(before, item), find(shown, item)];
      return old && onScreen ? startOf(old, onScreen, item) : item;
    });
  }
  if (isObject(before) && isObject(shown) && isObject(current)) {
    const keys = new Set([...Object.keys(current), ...Object.keys(before), ...Object.keys(shown)]);
    return Object.fromEntries([...keys].map((key) => [key, startOf(before[key], shown[key], current[key])]));
  }
  return before;
}

/** For the demo. What the backend stores of an edit that wins: only what it changed, but that also where `current` was changed since `before`. */
export function applyEdit<T>(before: T, after: T, current: T): T {
  return mergeEdit(before, after, takeBack(before, after, current) as T).merged;
}

/** `current`, but where the edit changes something, what was there `before` */
function takeBack(before: unknown, after: unknown, current: unknown): unknown {
  if (same(before, after)) return current;
  if (isList(before) && isList(after) && isList(current)) {
    return current.map((item) => {
      const [old, edited] = [find(before, item), find(after, item)];
      return old && edited ? takeBack(old, edited, item) : (old ?? item);
    });
  }
  if (isObject(before) && isObject(after) && isObject(current)) {
    const keys = new Set([...Object.keys(current), ...Object.keys(before), ...Object.keys(after)]);
    return Object.fromEntries([...keys].map((key) => [key, takeBack(before[key], after[key], current[key])]));
  }
  return before;
}

const NOT_TYPED_TEXT =
  /^(id|partOfSpeech|semanticDomains|publishIn|complexFormTypes|components|complexForms|variantOf|variants|pictures)$|Id$|At$/;

/**
 * The texts in `after` that `before` doesn't have in the same place.
 * The keys of a field with several texts are writing systems, of which "id" (Indonesian) is one.
 */
export function changedTexts(before: unknown, after: unknown, isField = false): string[] {
  if (same(before, after)) return [];
  if (typeof after === 'string') return after ? [after] : [];
  if (isRichString(after)) return changedTexts(undefined, asString(after));
  if (isList(after)) return after.flatMap((item) => changedTexts(isList(before) ? find(before, item) : undefined, item));
  if (!isObject(after)) return [];
  return Object.entries(after)
    .filter(([key]) => isField || !NOT_TYPED_TEXT.test(key))
    .flatMap(([key, value]) => changedTexts(isObject(before) ? before[key] : undefined, value, !isList(value)));
}

export function same(a: unknown, b: unknown): boolean {
  return comparable(a) === comparable(b);
}

/**
 * Ignores what the backend changes when it stores an entry: it decomposes a text, omits an empty one and may
 * list a link's types in another order.
 */
function comparable(value: unknown): string | undefined {
  return JSON.stringify(value, (_key, part: unknown) => {
    if (part === '' || part === null || (isRichString(part) && !asString(part))) return undefined;
    if (!part || typeof part !== 'object' || Array.isArray(part)) return part;
    if (isComponent(part)) return [idOf(part), part.componentEntryId];
    if (isVariantLink(part)) return [variantKey(part), part.types.map((type) => type.id).sort(), part.hideMinorEntry, part.comment];
    return Object.fromEntries(Object.entries(part).sort(([a], [b]) => (a < b ? -1 : 1)));
  })?.normalize();
}

function find(list: Item[], wanted: Item): Item | undefined {
  return list.find((item) => idOf(item) === idOf(wanted));
}

/**
 * A component or variant gets another id from the backend, or none, so it is recognised by what it links. Not by the
 * entry of a linked sense: the sense can move to another entry, and the link with it.
 */
function idOf(item: Item | IComplexFormComponent | IVariant): string {
  if (isVariantLink(item)) return [item.variantEntryId, item.mainSenseId ?? item.mainEntryId].join();
  if (!isComponent(item)) return item.id;
  return [item.complexFormEntryId, item.componentSenseId ?? item.componentEntryId].join();
}

function isComponent(value: object): value is IComplexFormComponent {
  return 'complexFormEntryId' in value;
}

function isVariantLink(value: object): value is IVariant {
  return 'variantEntryId' in value;
}

/** The order of the items that are also in `other`. */
function order(list: Item[], other: Item[]): string {
  return list.filter((item) => find(other, item)).map(idOf).join();
}

function isList(value: unknown): value is Item[] {
  return Array.isArray(value) && value.every((item) => isObject(item) && ('id' in item || isComponent(item) || isVariantLink(item)));
}

function isObject(value: unknown): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value) && !isRichString(value);
}

export function isRichString(value: unknown): value is IRichString {
  return !!value && typeof value === 'object' && 'spans' in value;
}
