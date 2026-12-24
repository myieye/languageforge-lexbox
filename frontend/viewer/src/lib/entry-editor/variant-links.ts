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

export type TypeToggle = {id: string; on: boolean};

/** Only touches the toggled types, so ones this project doesn't know stay */
export function toggleTypes(types: IVariant['types'], toggles: TypeToggle[]): IVariant['types'] {
  const toggled = toggles.reduce((types, {id, on}) => {
    // "Unspecified" only stands in until there is a real type
    const others = types.filter(type => type.id !== id && !(on && type.id === unspecifiedVariantTypeId));
    return on ? [...others, {id, order: Math.max(0, ...others.map(type => type.order)) + 1}] : others;
  }, types);
  // Ticked and unticked again: "Unspecified" comes back
  const wasUnspecified = types.some(type => type.id === unspecifiedVariantTypeId) && !toggles.some(({id}) => id === unspecifiedVariantTypeId);
  return !toggled.length && wasUnspecified ? types : toggled;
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
