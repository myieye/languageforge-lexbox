import type {IMultiString} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';

/** Same rule as FwDataMiniLcmApi.AddAllomorph: they share a text, and don't differ where both have one */
export function isSameForm(a: ReadonlyDeep<IMultiString>, b: ReadonlyDeep<IMultiString>): boolean {
  const shared = Object.keys(a).filter(wsId => a[wsId] && b[wsId]);
  return !!shared.length && shared.every(wsId => a[wsId].normalize() === b[wsId].normalize());
}

/** The same text in every writing system */
export function isEqualForm(a: ReadonlyDeep<IMultiString>, b: ReadonlyDeep<IMultiString>): boolean {
  return Object.keys({...a, ...b}).every(wsId => (a[wsId] ?? '').normalize() === (b[wsId] ?? '').normalize());
}
