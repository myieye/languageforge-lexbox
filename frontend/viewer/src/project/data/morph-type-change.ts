import {MorphTypeKind, type IEntry} from '$lib/dotnet-types';
import {AFFIXES} from './morph-type-groups';

export type MorphTypeChangeProblem = 'unsupported' | 'hasComponents';

const NOT_CHANGEABLE: readonly MorphTypeKind[] = [MorphTypeKind.Unknown, MorphTypeKind.Circumfix];
const ROOTS: readonly MorphTypeKind[] = [MorphTypeKind.Root, MorphTypeKind.BoundRoot];

/**
 * Why an existing entry can't get this morph type.
 * Same rules as MiniLcmApiValidationWrapper and MorphTypeKindExtensions.CanChangeTo
 */
export function morphTypeChangeProblem(entry: Pick<IEntry, 'morphType' | 'components'>, to: MorphTypeKind): MorphTypeChangeProblem | undefined {
  const from = entry.morphType;
  if (from === to) return undefined;
  if (NOT_CHANGEABLE.includes(from) || NOT_CHANGEABLE.includes(to)) return 'unsupported';
  if (AFFIXES.includes(from) !== AFFIXES.includes(to)) return 'unsupported';
  if (ROOTS.includes(to) && entry.components.length) return 'hasComponents';
  return undefined;
}
