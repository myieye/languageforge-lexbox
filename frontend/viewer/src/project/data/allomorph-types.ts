import {MorphTypeKind, type IAllomorph, type IEntry, type IMultiString} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';

/** The morph types an allomorph can be added with. Same rules as MorphTypeKindExtensions.AllomorphTypes */
export function allomorphTypes(entry: ReadonlyDeep<Pick<IEntry, 'morphType' | 'components'>>): MorphTypeKind[] {
  const stems = [MorphTypeKind.Stem, MorphTypeKind.BoundStem];
  switch (entry.morphType) {
    case MorphTypeKind.Root:
    case MorphTypeKind.BoundRoot:
    case MorphTypeKind.Stem:
    case MorphTypeKind.BoundStem:
      return entry.components.length ? stems : [...stems, MorphTypeKind.Root, MorphTypeKind.BoundRoot];
    case MorphTypeKind.Circumfix:
      return [MorphTypeKind.Prefix, MorphTypeKind.Suffix];
    case MorphTypeKind.Prefix:
    case MorphTypeKind.Suffix:
    case MorphTypeKind.Particle:
    case MorphTypeKind.Phrase:
    case MorphTypeKind.Clitic:
    case MorphTypeKind.Enclitic:
    case MorphTypeKind.Proclitic:
      return [entry.morphType];
    default:
      return [];
  }
}

type Form = Pick<IAllomorph, 'form' | 'morphType'>;

/** Same rule as MiniLcmApiValidationWrapper.AddAllomorph: they share a text, and don't differ where both have one */
export function isSameAllomorph(a: ReadonlyDeep<Form>, b: ReadonlyDeep<Form>): boolean {
  if (a.morphType !== b.morphType) return false;
  const shared = Object.keys(a.form).filter(wsId => a.form[wsId] && b.form[wsId]);
  return !!shared.length && shared.every(wsId => a.form[wsId].normalize() === b.form[wsId].normalize());
}

export function withoutEmptyTexts(form: ReadonlyDeep<IMultiString>): IMultiString {
  return Object.fromEntries(Object.entries(form).filter(([, text]) => text));
}
