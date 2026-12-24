import type {IActivityChangeInfo, IChangeEntity} from '$lib/dotnet-types';
import {formatSenseLabel} from '$lib/entry-editor/sense-ref';
import type {IActivitySenseName} from '$lib/dotnet-types/generated-types/LcmCrdt/IActivitySenseName';
import {isObjectType} from '$lib/entry-editor/diff-view/diff-fields';

/** How the activity preview names a change: each kind gets its own header. */
export type ChangeKind = 'entry' | 'sense' | 'example' | 'complexFormComponent' | 'variant' | 'object' | 'unknown';

export function changeKind(entityType: string): ChangeKind {
  switch (entityType) {
    case 'Entry': return 'entry';
    case 'Sense': return 'sense';
    case 'ExampleSentence': return 'example';
    case 'ComplexFormComponent': return 'complexFormComponent';
    case 'Variant': return 'variant';
    default: return isObjectType(entityType) ? 'object' : 'unknown';
  }
}

/** A link between two entries, named by both of them instead of by one. */
export function isLink(kind: ChangeKind): kind is 'complexFormComponent' | 'variant' {
  return kind === 'complexFormComponent' || kind === 'variant';
}

/** The change's serialized type discriminator, e.g. "SetOrderChange:Sense", which the generated IChange type leaves out. */
function changeTypeKey(change: IChangeEntity | undefined): string | undefined {
  const type = (change?.change as {$type?: unknown} | undefined)?.$type;
  return typeof type === 'string' ? type : undefined;
}

/** A reorder only changes the entity's place in its parent's list, which none of its fields show. */
export function isReorder(change: IChangeEntity | undefined): boolean {
  return changeTypeKey(change)?.startsWith('SetOrderChange:') ?? false;
}

export type ChangeBadge = 'added' | 'deleted' | 'removed' | 'moved';

/**
 * What a change did to its entity, when that's more than an edit. No before means the change created the entity,
 * no after means it deleted it. Deleting a link removes it.
 */
export function changeBadge(kind: ChangeKind, {before, after, reorder}: {before?: object; after?: object; reorder: boolean}): ChangeBadge | undefined {
  if (kind === 'unknown') return undefined;
  if (reorder) return 'moved';
  if (!before && after) return 'added';
  if (before && !after) return isLink(kind) ? 'removed' : 'deleted';
  return undefined;
}

/** A parent's current name, as text plus the homograph number of an entry. */
export type CrumbText = {text: string; homographNumber?: number};

export function senseText(sense: IActivitySenseName | undefined): string | undefined {
  return sense && formatSenseLabel(sense.number, sense.label);
}

/**
 * The parents a change's header names before its identity. A sense's entry, an example's entry and sense, a
 * link's complex form or variant. Empty when the backend couldn't resolve them.
 */
export function parentCrumb(kind: ChangeKind, info: IActivityChangeInfo | undefined): CrumbText[] {
  const entry = info?.entry?.headword ? {text: info.entry.headword, homographNumber: info.entry.homographNumber} : undefined;
  switch (kind) {
    case 'sense':
    case 'complexFormComponent':
    case 'variant':
      // A sense's own name is the header's identity
      return entry ? [entry] : [];
    case 'example': {
      const sense = senseText(info?.sense);
      return [...(entry ? [entry] : []), ...(sense ? [{text: sense}] : [])];
    }
    default:
      return [];
  }
}
