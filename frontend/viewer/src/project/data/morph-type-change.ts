import {MorphTypeKind, type IEntry} from '$lib/dotnet-types';
import {AFFIXES} from './morph-type-groups';

export type MorphTypeChangeProblem = 'unsupported' | 'hasComponents' | 'hasAllomorphs';

const ROOTS: readonly MorphTypeKind[] = [MorphTypeKind.Root, MorphTypeKind.BoundRoot];
const BOUND: readonly MorphTypeKind[] = [MorphTypeKind.BoundRoot, MorphTypeKind.BoundStem];

/**
 * Why an existing entry can't get this morph type.
 * Same rules as MiniLcmApiValidationWrapper and MorphTypeKindExtensions.CanChangeTo
 */
export function morphTypeChangeProblem(entry: Pick<IEntry, 'morphType' | 'components'>, to: MorphTypeKind, hasAllomorphs = false): MorphTypeChangeProblem | undefined {
  const from = entry.morphType;
  if (from === to) return undefined;
  if (from === MorphTypeKind.Circumfix || to === MorphTypeKind.Circumfix || to === MorphTypeKind.Unknown) return 'unsupported';
  if (AFFIXES.includes(from) !== AFFIXES.includes(to)) return 'unsupported';
  if (ROOTS.includes(to) && entry.components.length) return 'hasComponents';
  // Only the lexeme form would change, and FieldWorks' parser doesn't recognise it beside allomorphs that differ in this
  if (hasAllomorphs && BOUND.includes(from) !== BOUND.includes(to)) return 'hasAllomorphs';
  return undefined;
}
