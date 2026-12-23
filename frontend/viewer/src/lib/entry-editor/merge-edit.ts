import type {IRichString} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IRichString';
import {asString} from '$project/data';

type Item = {id: string};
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

function merge(before: unknown, after: unknown, current: unknown, conflicts: Conflict[]): unknown {
  if (same(before, after) || same(current, after)) return current;
  if (same(current, before)) return after;
  if (isList(before) && isList(after) && isList(current)) return mergeLists(before, after, current, conflicts);
  if (isObject(before) && isObject(after) && isObject(current)) {
    const keys = new Set([...Object.keys(current), ...Object.keys(before), ...Object.keys(after)]);
    return Object.fromEntries([...keys].map((key) => [key, merge(before[key], after[key], current[key], conflicts)]));
  }
  conflicts.push({texts: changedTexts(before, after), deleted: false});
  return current;
}

function mergeLists(before: Item[], after: Item[], current: Item[], conflicts: Conflict[]): Item[] {
  const merged = current
    .filter((item) => find(after, item) || !same(item, find(before, item)))
    .map((item) => (find(after, item) ? (merge(find(before, item), find(after, item), item, conflicts) as Item) : item));
  after.forEach((item, i) => {
    if (find(current, item)) return;
    const old = find(before, item);
    if (!old) merged.splice(i, 0, item);
    else if (!same(old, item)) conflicts.push({texts: changedTexts(old, item), deleted: true});
  });

  const wasReordered = ids(before.filter((item) => find(after, item))) !== ids(after.filter((item) => find(before, item)));
  if (wasReordered && ids(before) === ids(current)) return after.flatMap((item) => find(merged, item) ?? []);
  if (wasReordered && ids(after) !== ids(current)) conflicts.push({texts: [], deleted: false});
  return merged;
}

const NOT_TYPED_TEXT =
  /^(id|partOfSpeech|semanticDomains|publishIn|complexFormTypes|components|complexForms|pictures)$|Id$|At$/;

/** The texts in `after` that `before` doesn't have in the same place. */
export function changedTexts(before: unknown, after: unknown): string[] {
  if (same(before, after)) return [];
  if (typeof after === 'string') return after ? [after] : [];
  if (isRichString(after)) return changedTexts(undefined, asString(after));
  if (isList(after)) return after.flatMap((item) => changedTexts(isList(before) ? find(before, item) : undefined, item));
  if (!isObject(after)) return [];
  return Object.entries(after)
    .filter(([key]) => !NOT_TYPED_TEXT.test(key))
    .flatMap(([key, value]) => changedTexts(isObject(before) ? before[key] : undefined, value));
}

function same(a: unknown, b: unknown): boolean {
  // The backend stores text decomposed
  return JSON.stringify(a)?.normalize() === JSON.stringify(b)?.normalize();
}

function find(list: Item[], {id}: Item): Item | undefined {
  return list.find((item) => item.id === id);
}

function ids(list: Item[]): string {
  return list.map((item) => item.id).join();
}

function isList(value: unknown): value is Item[] {
  return Array.isArray(value) && value.every((item) => isObject(item) && 'id' in item);
}

function isObject(value: unknown): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value) && !isRichString(value);
}

function isRichString(value: unknown): value is IRichString {
  return !!value && typeof value === 'object' && 'spans' in value;
}
