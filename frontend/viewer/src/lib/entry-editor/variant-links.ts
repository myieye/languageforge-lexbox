import type {IEntry, IVariant} from '$lib/dotnet-types';
import {gt} from 'svelte-i18n-lingui';
import {unspecifiedVariantTypeId} from '$project/data/variant-types';
import type {ReadonlyDeep} from 'type-fest';

/** What identifies a link: it has no id in a FieldWorks project */
export function variantKey({variantEntryId, mainEntryId, mainSenseId}: ReadonlyDeep<IVariant>): string {
  return [variantEntryId, mainEntryId, mainSenseId ?? ''].join('|');
}

export function isVariant(entry: ReadonlyDeep<IEntry>): boolean {
  return entry.variantOf.length > 0;
}

/** The headwords stored on the links, for places that don't load the main entries. A word can be a variant of two senses. */
export function mainHeadwords(entry: ReadonlyDeep<IEntry>): string {
  return [...new Set(entry.variantOf.map(v => v.mainHeadword || '–'))].join(', ');
}

/** Each main entry once, with the types of all links to it: the links to its senses would look like repetitions. */
export function mainEntries(entry: ReadonlyDeep<IEntry>, typeNames: (types: ReadonlyDeep<IVariant['types']>) => string[]) {
  return [...new Set(entry.variantOf.map(v => v.mainEntryId))].map(id => {
    const links = entry.variantOf.filter(v => v.mainEntryId === id);
    const types = links.flatMap(v => v.types).filter(type => type.id !== unspecifiedVariantTypeId);
    return {id, headword: links[0].mainHeadword || '–', types: [...new Set(typeNames(types))].join(', ')};
  });
}

export type TypeToggle = {id: string; on: boolean};

/** Only touches the toggled types, so ones this project doesn't know stay */
export function toggleTypes(types: IVariant['types'], toggles: TypeToggle[]): IVariant['types'] {
  const ticked = new Set(types.map(type => type.id));
  // "Unspecified" only stands in until there is a real type
  const standsIn = ticked.has(unspecifiedVariantTypeId) && !toggles.some(({id}) => id === unspecifiedVariantTypeId);
  for (const {id, on} of toggles) {
    if (on) ticked.delete(unspecifiedVariantTypeId);
    if (on) ticked.add(id);
    else ticked.delete(id);
  }
  if (!ticked.size && standsIn) return types;
  const added = [...ticked].filter(id => !types.some(type => type.id === id));
  return [...types.filter(({id}) => ticked.has(id)), ...added.map(id => ({id}))];
}

const MAX_NAMES = 5;

/** The links a delete takes along, for its confirmation. With a sense: only what the sense takes along. */
export function deleteWarning(entry: ReadonlyDeep<IEntry>, senseId?: string): string | undefined {
  const variants = entry.variants.filter(v => !senseId || v.mainSenseId === senseId);
  const names = [...new Set(variants.map(v => v.variantHeadword || '–'))];
  const listed = names.slice(0, MAX_NAMES).join(', ') + (names.length > MAX_NAMES ? ', …' : '');
  const main = senseId ? '' : mainHeadwords(entry);
  return [
    main && gt`It is a variant of ${main}.`,
    names.length && gt`It has variants: ${listed}. They won't be deleted, but they will no longer be linked to it.`,
  ].filter(Boolean).join(' ') || undefined;
}
