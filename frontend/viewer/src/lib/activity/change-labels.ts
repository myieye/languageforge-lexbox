import {msg} from 'svelte-i18n-lingui';
import type {ChangeType} from '$lib/dotnet-types/generated-types/LcmCrdt/ChangeType';
import type {IChangeContext, IChangeEntity} from '$lib/dotnet-types';
import {changeType, isClosingThread} from './change-summary';
import {vt, type ViewText} from '$lib/views/view-text';

/**
 * What each kind of change is called on screen: in the activity filter and as the title of a change. A new backend
 * change type fails type-checking until it gets a name.
 */
/* eslint-disable @typescript-eslint/naming-convention -- keys are backend change-type discriminators */
const CHANGE_LABELS: Record<ChangeType, ViewText> = {
  CreateEntryChange: vt(msg`Create entry`, msg`Create word`),
  'jsonPatch:Entry': vt(msg`Edit entry`, msg`Edit word`),
  'delete:Entry': vt(msg`Delete entry`, msg`Delete word`),
  AddEntryComponentChange: msg`Add component`,
  'delete:ComplexFormComponent': msg`Remove component`,
  'SetOrderChange:ComplexFormComponent': msg`Reorder components`,
  AddComplexFormTypeChange: msg`Add complex form type`,
  RemoveComplexFormTypeChange: msg`Remove complex form type`,
  AddPublicationChange: vt(msg`Add entry to publication`, msg`Add word to publication`),
  RemovePublicationChange: vt(msg`Remove entry from publication`, msg`Remove word from publication`),
  ReplacePublicationChange: vt(msg`Move entry to another publication`, msg`Move word to another publication`),
  // Follows a sense that moved; nobody chose anything
  AddVariantChange: msg`Add variant`,
  'jsonPatch:Variant': msg`Edit variant`,
  'delete:Variant': msg`Remove variant`,
  AddVariantTypeChange: msg`Add variant type`,
  RemoveVariantTypeChange: msg`Remove variant type`,
  'Merge:Entry': vt(msg`Merge entries`, msg`Merge words`),
  'UndoMerge:Entry': vt(msg`Undo a merge of entries`, msg`Undo a merge of words`),
  'DeleteWithMerged:Entry': vt(msg`Delete entry with what was merged into it`, msg`Delete word with what was merged into it`),
  // The parts of a merge
  'SetCustomFieldText:Entry': vt(msg`Edit custom field of entry`, msg`Edit custom field of word`),

  CreateSenseChange: vt(msg`Add sense`, msg`Add meaning`),
  'jsonPatch:Sense': vt(msg`Edit sense`, msg`Edit meaning`),
  'delete:Sense': vt(msg`Delete sense`, msg`Delete meaning`),
  'SetOrderChange:Sense': vt(msg`Reorder senses`, msg`Reorder meanings`),
  'SetParentChange:Sense': vt(msg`Change which sense it is under`, msg`Change which meaning it is under`),
  MoveSenseToEntryChange: vt(msg`Move sense to another entry`, msg`Move meaning to another word`),
  SetPartOfSpeechChange: vt(msg`Change grammatical info.`, msg`Change part of speech`),
  AddSemanticDomainChange: msg`Add semantic domain`,
  RemoveSemanticDomainChange: msg`Remove semantic domain`,
  ReplaceSemanticDomainChange: msg`Change semantic domain`,
  CreateSensePictureChange: msg`Add picture`,
  UpdateSensePictureChange: msg`Edit picture`,
  RemoveSensePictureChange: msg`Remove picture`,
  ReorderSensePictureChange: msg`Reorder pictures`,
  'Merge:Sense': vt(msg`Merge senses`, msg`Merge meanings`),
  'UndoMerge:Sense': vt(msg`Undo a merge of senses`, msg`Undo a merge of meanings`),
  'DeleteWithMerged:Sense': vt(msg`Delete sense with what was merged into it`, msg`Delete meaning with what was merged into it`),
  'SetCustomFieldText:Sense': vt(msg`Edit custom field of sense`, msg`Edit custom field of meaning`),

  CreateExampleSentenceChange: msg`Add example`,
  'jsonPatch:ExampleSentence': msg`Edit example`,
  'delete:ExampleSentence': msg`Delete example`,
  'SetOrderChange:ExampleSentence': msg`Reorder examples`,
  MoveExampleSentenceToSenseChange: vt(msg`Move example to another sense`, msg`Move example to another meaning`),
  AddTranslationChange: msg`Add translation`,
  UpdateTranslationChange: msg`Edit translation`,
  RemoveTranslationChange: msg`Remove translation`,
  // Sync repairs old data with it; nobody chose anything
  SetFirstTranslationIdChange: msg`Repair translation`,
  'SetCustomFieldText:ExampleSentence': msg`Edit custom field of example`,

  'create:remote-resource': msg`Add media file`,
  'create:pendingUpload': msg`Add media file to upload later`,
  'uploaded:RemoteResource': msg`Upload media file`,
  'set:remote-resource-metadata': msg`Edit media file details`,
  'delete:RemoteResource': msg`Delete media file`,

  CreateCommentThreadChange: msg`Start conversation`,
  CreateUserCommentChange: msg`Add comment`,
  EditUserCommentChange: msg`Edit comment`,
  'delete:UserComment': msg`Delete comment`,
  SetCommentThreadStatusChange: msg`Resolve or reopen conversation`,
  'delete:CommentThread': msg`Delete conversation`,

  CreatePartOfSpeechChange: msg`Create part of speech`,
  'jsonPatch:PartOfSpeech': msg`Edit part of speech`,
  'delete:PartOfSpeech': msg`Delete part of speech`,
  CreateSemanticDomainChange: msg`Create semantic domain`,
  'jsonPatch:SemanticDomain': msg`Edit semantic domain`,
  'delete:SemanticDomain': msg`Delete semantic domain`,
  CreatePublicationChange: msg`Create publication`,
  'jsonPatch:Publication': msg`Edit publication`,
  'delete:Publication': msg`Delete publication`,
  SetMainPublicationChange: msg`Set main publication`,
  CreateComplexFormType: msg`Create complex form type`,
  'jsonPatch:ComplexFormType': msg`Edit complex form type`,
  'delete:ComplexFormType': msg`Delete complex form type`,
  CreateVariantTypeChange: msg`Create variant type`,
  'jsonPatch:VariantType': msg`Edit variant type`,
  'delete:VariantType': msg`Delete variant type`,
  CreateCustomFieldDefinitionChange: msg`Create custom field`,
  EditCustomFieldDefinitionChange: msg`Edit custom field`,
  'delete:CustomFieldDefinition': msg`Delete custom field`,
  CreateMorphTypeChange: msg`Create morph type`,
  'jsonPatch:MorphType': msg`Edit morph type`,
  CreateWritingSystemChange: msg`Create writing system`,
  'jsonPatch:WritingSystem': msg`Edit writing system`,
  'delete:WritingSystem': msg`Delete writing system`,
  'SetOrderChange:WritingSystem': msg`Reorder writing systems`,
  CreateReversalEntryChange: msg`Create reversal entry`,
  'jsonPatch:ReversalEntry': msg`Edit reversal entry`,
  'delete:ReversalEntry': msg`Delete reversal entry`,
  'SetParentChange:ReversalEntry': msg`Move reversal entry`,
  'SetOrderChange:ReversalEntry': msg`Reorder reversal entries`,
  AddReversalSenseChange: vt(msg`Add sense to reversal entry`, msg`Add meaning to reversal entry`),
  RemoveReversalSenseChange: vt(msg`Remove sense from reversal entry`, msg`Remove meaning from reversal entry`),
  SetReviewMarkChange: msg`Mark or unmark as reviewed`,
  CreateCustomViewChange: msg`Create custom view`,
  EditCustomViewChange: msg`Edit custom view`,
  'delete:CustomView': msg`Delete custom view`,
  SetViewAssignmentChange: msg`Set default view`,
  CreatePluginChange: msg`Add plugin`,
  EditPluginChange: msg`Edit plugin`,
  'delete:Plugin': msg`Delete plugin`,
};
/* eslint-enable @typescript-eslint/naming-convention */

/** A change type this version doesn't have, so a newer one made it */
export const UNKNOWN_CHANGE = msg`Change from a newer version of FieldWorks Lite`;

export function changeTypeLabel(type: string): ViewText {
  return Object.hasOwn(CHANGE_LABELS, type) ? CHANGE_LABELS[type as ChangeType] : UNKNOWN_CHANGE;
}

function restoreLabel(entityType: string): ViewText | undefined {
  if (entityType === 'Entry') return vt(msg`Restore entry`, msg`Restore word`);
  if (entityType === 'Sense') return vt(msg`Restore sense`, msg`Restore meaning`);
  if (entityType === 'ExampleSentence') return msg`Restore example`;
  return undefined;
}

/** The name of one change, which can say more than its type: what it did to a conversation, or that it brought an entry back. */
export function changeLabel({change}: IChangeEntity, {entityType, previousSnapshot, snapshot}: IChangeContext): ViewText {
  const undeleted = !!previousSnapshot?.deletedAt && !!snapshot && !snapshot.deletedAt;
  const type = changeType(change);
  const restore = undeleted && !type.startsWith('UndoMerge:') ? restoreLabel(entityType) : undefined;
  if (restore) return restore;
  if (type === 'SetCommentThreadStatusChange') return isClosingThread(change) ? msg`Resolve conversation` : msg`Reopen conversation`;
  return changeTypeLabel(type);
}
