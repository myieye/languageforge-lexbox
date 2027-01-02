import type {IActivityChangeInfo, IChangeEntity, IComplexFormComponent, IVariant} from '$lib/dotnet-types';
import {formatSenseLabel} from '$lib/entry-editor/sense-ref';
import type {IActivitySenseName} from '$lib/dotnet-types/generated-types/LcmCrdt/IActivitySenseName';
import type {AnchorText} from '$lib/entry-editor/diff-view/anchor-text';
import {isCommentType, isObjectType} from '$lib/entry-editor/diff-view/diff-fields';

/** The view assignment for everyone in the project, which is its default view. The backend's `ViewAssignment.EveryoneId` */
export const EVERYONE_VIEW_ASSIGNMENT_ID = '7a82333b-75cd-41cc-ace5-1a9652551cb8';

/** How the activity preview names a change: each kind gets its own header. */
export type ChangeKind = 'entry' | 'sense' | 'example' | 'complexFormComponent' | 'variant' | 'object' | 'comment' | 'reviewMark' | 'unknown';

export function changeKind(entityType: string): ChangeKind {
  switch (entityType) {
    case 'Entry': return 'entry';
    case 'Sense': return 'sense';
    case 'ExampleSentence': return 'example';
    case 'ComplexFormComponent': return 'complexFormComponent';
    case 'Variant': return 'variant';
    case 'ReviewMark': return 'reviewMark';
    default:
      if (isObjectType(entityType)) return 'object';
      return isCommentType(entityType) ? 'comment' : 'unknown';
  }
}

/** A link between two entries, named by both of them instead of by one. */
export function isLink(kind: ChangeKind): kind is 'complexFormComponent' | 'variant' {
  return kind === 'complexFormComponent' || kind === 'variant';
}

type LinkEnd = {id: string; headword: string | undefined; senseId?: string};

/** A link reads "<from> part of <to>" or "<from> variant of <to>". Only the component and the main entry can be a sense. */
export function linkEnds(kind: ChangeKind, link: object | undefined): {from: LinkEnd; to: LinkEnd} | undefined {
  if (!link) return undefined;
  if (kind === 'complexFormComponent') {
    const cfc = link as IComplexFormComponent;
    return {
      from: {id: cfc.componentEntryId, headword: cfc.componentHeadword, senseId: cfc.componentSenseId},
      to: {id: cfc.complexFormEntryId, headword: cfc.complexFormHeadword},
    };
  }
  if (kind === 'variant') {
    const variant = link as IVariant;
    return {
      from: {id: variant.variantEntryId, headword: variant.variantHeadword},
      to: {id: variant.mainEntryId, headword: variant.mainHeadword, senseId: variant.mainSenseId},
    };
  }
  return undefined;
}

/** The change's serialized type discriminator, e.g. "SetOrderChange:Sense", which the generated IChange type leaves out. */
function changeTypeKey(change: IChangeEntity | undefined): string | undefined {
  const type = (change?.change as {$type?: unknown} | undefined)?.$type;
  return typeof type === 'string' ? type : undefined;
}

/** It only changes the entity's place in its parent's list, or its parent. None of its fields show that. */
export function isReorder(change: IChangeEntity | undefined): boolean {
  return /^(SetOrderChange:|MoveSenseToEntryChange$|MoveExampleSentenceToSenseChange$)/.test(changeTypeKey(change) ?? '');
}

/** With `DeleteWithMerged:`, which also takes along what was merged into it. */
export function isDelete(change: IChangeEntity | undefined): boolean {
  return /^(delete|DeleteWithMerged):/.test(changeTypeKey(change) ?? '');
}

/** 'merged': gone, but into another one */
export type ChangeBadge = 'added' | 'restored' | 'deleted' | 'merged' | 'removed' | 'moved';

/**
 * What a change did to its entity, when that's more than an edit. No before means the change created the entity
 * (again, if it `wasDeleted`),
 * no after means it deleted it. Deleting a link removes it.
 */
export function changeBadge(kind: ChangeKind, {before, after, reorder, wasDeleted = false}: {before?: object; after?: object; reorder: boolean; wasDeleted?: boolean}): ChangeBadge | undefined {
  if (kind === 'unknown' || kind === 'reviewMark') return undefined;
  if (!before && after) return wasDeleted ? 'restored' : 'added';
  if (before && !after) return isLink(kind) ? 'removed' : 'deleted';
  return reorder ? 'moved' : undefined;
}

/** Whether the entry is no longer called what the change left it as, or what it was called when the change deleted it. */
export function headwordMovedOn(anchor: AnchorText, current: AnchorText): boolean {
  const left = anchor.after === undefined
    ? {text: anchor.before, homograph: anchor.beforeHomograph}
    : {text: anchor.after, homograph: anchor.afterHomograph};
  return (left.text || undefined) !== (current.after || undefined) || (left.homograph ?? 0) !== (current.afterHomograph ?? 0);
}

/** A parent's current name, as text plus the homograph number of an entry. */
export type CrumbText = {text: string; homographNumber?: number};

export function senseText(sense: IActivitySenseName | undefined): string | undefined {
  return sense && formatSenseLabel(sense.number, sense.label);
}

/** A link to a sense that moved into the linking entry has the same entry at both ends */
export function oncePerEntry<T extends {entryId: string}>(actions: (T | undefined)[]): T[] {
  const present = actions.filter(a => !!a);
  return present.filter((action, i) => present.findIndex(other => other.entryId === action.entryId) === i);
}

/**
 * The parents a change's header names before its identity. A sense's entry, an example's or comment's entry and
 * sense, a link's complex form or variant. Empty when the backend couldn't resolve them.
 */
export function parentCrumb(kind: ChangeKind, info: IActivityChangeInfo | undefined): CrumbText[] {
  const entry = info?.entry?.headword ? {text: info.entry.headword, homographNumber: info.entry.homographNumber} : undefined;
  switch (kind) {
    case 'sense':
    case 'complexFormComponent':
    case 'variant':
      // A sense's own name is the header's identity
      return entry ? [entry] : [];
    case 'example':
    case 'comment': {
      const sense = senseText(info?.sense);
      return [...(entry ? [entry] : []), ...(sense ? [{text: sense}] : [])];
    }
    default:
      return [];
  }
}
