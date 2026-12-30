/* eslint-disable @typescript-eslint/naming-convention -- keys below are backend change-type discriminators and entity-type suffixes; all are intentionally PascalCase */
/** What a change type is about, for grouping the activity-type filter: what was touched, not which change class did it. */
export type ChangeTypeSection =
  | 'entry'
  | 'sense'
  | 'example'
  | 'media'
  | 'comments'
  | 'vocabulary';

/** In the order the filter shows them */
export const CHANGE_TYPE_SECTIONS: readonly ChangeTypeSection[] = [
  'entry',
  'sense',
  'example',
  'media',
  'comments',
  'vocabulary',
];

const SUFFIX_SECTIONS: Record<string, ChangeTypeSection> = {
  Entry: 'entry',
  // A component link concerns the entries at both ends; it's an entry-level structure either way.
  ComplexFormComponent: 'entry',
  Variant: 'entry',
  Sense: 'sense',
  ExampleSentence: 'example',
  RemoteResource: 'media',
  UserComment: 'comments',
  CommentThread: 'comments',
  PartOfSpeech: 'vocabulary',
  SemanticDomain: 'vocabulary',
  Publication: 'vocabulary',
  ComplexFormType: 'vocabulary',
  VariantType: 'vocabulary',
  CustomFieldDefinition: 'vocabulary',
  ReversalEntry: 'vocabulary',
  MorphType: 'vocabulary',
  WritingSystem: 'vocabulary',
  CustomView: 'vocabulary',
  ViewAssignment: 'vocabulary',
  Plugin: 'vocabulary',
};

// Grouped by the entity whose content they change: adding a semantic domain to a sense is a sense change.
const TYPED_SECTIONS: Record<string, ChangeTypeSection> = {
  CreateEntryChange: 'entry',
  SetReviewMarkChange: 'entry',
  AddEntryComponentChange: 'entry',
  AddComplexFormTypeChange: 'entry',
  RemoveComplexFormTypeChange: 'entry',
  AddPublicationChange: 'entry',
  RemovePublicationChange: 'entry',
  ReplacePublicationChange: 'entry',
  AddVariantChange: 'entry',
  AddVariantTypeChange: 'entry',
  RemoveVariantTypeChange: 'entry',

  CreateSenseChange: 'sense',
  MoveSenseToEntryChange: 'sense',
  'SetParentChange:Sense': 'sense',
  SetPartOfSpeechChange: 'sense',
  AddSemanticDomainChange: 'sense',
  RemoveSemanticDomainChange: 'sense',
  ReplaceSemanticDomainChange: 'sense',
  CreateSensePictureChange: 'sense',
  RemoveSensePictureChange: 'sense',
  UpdateSensePictureChange: 'sense',
  ReorderSensePictureChange: 'sense',

  CreateExampleSentenceChange: 'example',
  AddTranslationChange: 'example',
  RemoveTranslationChange: 'example',
  UpdateTranslationChange: 'example',
  SetFirstTranslationIdChange: 'example',
  MoveExampleSentenceToSenseChange: 'example',

  CreateCommentThreadChange: 'comments',
  CreateUserCommentChange: 'comments',
  EditUserCommentChange: 'comments',
  SetCommentThreadStatusChange: 'comments',

  CreatePartOfSpeechChange: 'vocabulary',
  CreateSemanticDomainChange: 'vocabulary',
  CreatePublicationChange: 'vocabulary',
  SetMainPublicationChange: 'vocabulary',
  CreateComplexFormType: 'vocabulary',
  CreateVariantTypeChange: 'vocabulary',
  CreateCustomFieldDefinitionChange: 'vocabulary',
  EditCustomFieldDefinitionChange: 'vocabulary',
  CreateReversalEntryChange: 'vocabulary',
  AddReversalSenseChange: 'vocabulary',
  RemoveReversalSenseChange: 'vocabulary',
  CreateMorphTypeChange: 'vocabulary',
  CreateWritingSystemChange: 'vocabulary',
  CreateCustomViewChange: 'vocabulary',
  EditCustomViewChange: 'vocabulary',
  SetViewAssignmentChange: 'vocabulary',
  CreatePluginChange: 'vocabulary',
  EditPluginChange: 'vocabulary',

  'create:remote-resource': 'media',
  'create:pendingUpload': 'media',
  'set:remote-resource-metadata': 'media',
};

/** For the test that every one is still a change type the backend has */
export const explicitlyGroupedChangeTypes: readonly string[] = Object.keys(TYPED_SECTIONS);

/** Undefined for a type this version does not know. A test fails for a generated type without a section. */
export function changeTypeSection(key: string): ChangeTypeSection | undefined {
  for (const prefix of ['jsonPatch:', 'delete:', 'SetOrderChange:', 'SetParentChange:', 'SetCustomFieldText:', 'Merge:', 'UndoMerge:', 'DeleteWithMerged:', 'uploaded:']) {
    if (key.startsWith(prefix)) return SUFFIX_SECTIONS[key.slice(prefix.length)];
  }
  return TYPED_SECTIONS[key];
}
