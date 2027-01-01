/* eslint-disable @typescript-eslint/naming-convention -- object keys here are backend change-type discriminators, entity-type suffixes, and wire-format property names; all are intentionally PascalCase */
import {entityFieldIds, type FieldId} from '$lib/views/entity-config';
import type {IChangeEntity} from '$lib/dotnet-types';
import type {IActivityChangeInfo} from '$lib/dotnet-types/generated-types/LcmCrdt/IActivityChangeInfo';
import type {IActivityEntryName} from '$lib/dotnet-types/generated-types/LcmCrdt/IActivityEntryName';
import type {IActivitySenseName} from '$lib/dotnet-types/generated-types/LcmCrdt/IActivitySenseName';
import type {ViewText} from '$lib/views/view-text';
import {isObjectType, objectDiffRows, type DiffRow, type ObjectType} from '$lib/entry-editor/diff-view/diff-fields';
import {changeKind, EVERYONE_VIEW_ASSIGNMENT_ID} from './change-header';
import type {ICommitMetadata} from '$lib/dotnet-types/generated-types/SIL/Harmony/Core/ICommitMetadata';
import {RESTORED_ENTRY_KEY} from './utils';
import type {IActivityChange} from '$lib/dotnet-types/generated-types/LcmCrdt/IActivityChange';

export type SummaryEntity = 'entry' | 'sense' | 'example';
export type CollectionKind = 'senses' | 'examples' | 'components' | 'writingSystems';
export type ObjectKind = Uncapitalize<ObjectType>;
/** Plural noun for a bulk-create collapse ("Created 100 semantic domains"). Keys mirror {@link BULK_CREATE_NOUNS}. */
export type BulkNoun =
  | 'entries'
  | 'senses'
  | 'examples'
  | 'partsOfSpeech'
  | 'semanticDomains'
  | 'publications'
  | 'complexFormTypes'
  | 'variantTypes'
  | 'morphTypes'
  | 'writingSystems'
  | 'reversalEntries'
  | 'customViews'
  | 'customFields'
  | 'plugins';

/**
 * A localization-free description of one thing that happened in a change. The render component
 * ({@link ChangeSummary.svelte}) turns these into localized sentences. Kept pure so it's unit-testable.
 * Labels are pulled from the change payload when free; an id-only change carries no label (we don't
 * resolve names per row — that would be a DB hit per activity).
 */
export type ChangeFact =
  | {kind: 'create'; entity: SummaryEntity; label?: string; audioOnly?: boolean}
  // `withMerged`: with what was merged into it before
  | {kind: 'delete'; entity: SummaryEntity; withMerged?: boolean}
  // Subject is the one that went (or came back, for `undo`), target the one it was merged into
  | {kind: 'merge'; entity: SummaryEntity; undo?: boolean}
  // A change, or a whole commit, that brought a deleted entry back
  | {kind: 'restoreEntry'}
  // The same for one that was deleted from an entry
  | {kind: 'restorePart'; entity: 'sense' | 'example'}
  // A patch whose fields aren't in any view
  | {kind: 'edit'; entity: SummaryEntity}
  // `audio` marks a media value (a recording): the value/ws are dropped and the summary shows an audio marker.
  | {kind: 'setField'; entity: SummaryEntity; fieldId: FieldId; ws?: string; value: string; audio?: boolean}
  // The system-assigned homograph number (a jsonPatch on a non-view field) — surfaced specifically, not as a generic patch.
  | {kind: 'setHomograph'; value: string}
  | {kind: 'clearField'; entity: SummaryEntity; fieldId: FieldId; ws?: string; audio?: boolean}
  | {kind: 'changeField'; entity: SummaryEntity; fieldId: FieldId}
  | {kind: 'addItem'; entity: SummaryEntity; fieldId: FieldId; label?: string}
  | {kind: 'removeItem'; entity: SummaryEntity; fieldId: FieldId}
  | {kind: 'replaceItem'; entity: SummaryEntity; fieldId: FieldId; label?: string}
  | {kind: 'reorder'; collection: CollectionKind}
  | {kind: 'moveSense'}
  | {kind: 'senseParent', isSubsense: boolean}
  | {kind: 'moveExample'}
  | {kind: 'componentLink'; action: 'add' | 'remove'}
  // Subject is the variant, target its main entry
  | {kind: 'variantLink'; action: 'add' | 'remove' | 'change'}
  // A type of a variant link, named by the target
  | {kind: 'variantType'; action: 'add' | 'remove'}
  // A text in a custom field, named by the target
  | {kind: 'customFieldText'; action: 'set' | 'clear'; ws?: string; value?: string; audio?: boolean}
  | {kind: 'setDefaultTranslation'}
  // A sense picture (a develop feature): added/removed/updated one, or reordered the list. Subject is the sense.
  | {kind: 'sensePicture'; action: 'add' | 'remove' | 'update' | 'reorder'}
  // The publication marked as the project's main one. Subject is the publication.
  | {kind: 'setMainPublication'}
  // The project's default view. Without a `viewId` it was taken away.
  | {kind: 'setDefaultView'; viewId?: string}
  | {kind: 'createObject'; object: ObjectKind; label?: string}
  | {kind: 'editObject'; object: ObjectKind; label?: string; readOnlyFields?: boolean}
  // A decoded field edit on a vocab object. `field` is the property name from the patch path.
  | {kind: 'editObjectField'; object: ObjectKind; field: string; ws?: string; value?: string; cleared?: boolean}
  | {kind: 'deleteObject'; object: ObjectKind}
  // A whole commit's worth of same-type creations collapsed to a count ("Created 100 semantic domains").
  | {kind: 'bulkCreate'; noun: BulkNoun; count: number}
  // A media resource (a substrate file — an audio recording or a picture). `audio` is set unless the
  // change says that the file is something else; `resourceId` lets the preview play it.
  | {kind: 'mediaResource'; action: 'add' | 'delete' | 'upload' | 'update'; resourceId?: string; audio?: boolean}
  // A discussion comment (a develop feature). Thread *creation* is deliberately fact-less: it only ever
  // accompanies its first comment, whose fact carries the line.
  | {kind: 'comment'; action: 'add' | 'edit' | 'delete'; text?: string}
  | {kind: 'commentThread'; action: 'close' | 'reopen' | 'delete'}
  | {kind: 'reviewMark'; action: 'set' | 'remove'}
  // A change type this version doesn't know
  | {kind: 'unknown'};

function mainEntity(suffix: string): SummaryEntity | undefined {
  const kind = changeKind(suffix);
  return kind === 'entry' || kind === 'sense' || kind === 'example' ? kind : undefined;
}

function objectKind(suffix: string): ObjectKind | undefined {
  return isObjectType(suffix) ? (suffix.charAt(0).toLowerCase() + suffix.slice(1)) as ObjectKind : undefined;
}

const ORDER_COLLECTION: Record<string, CollectionKind> = {
  Sense: 'senses',
  ExampleSentence: 'examples',
  ComplexFormComponent: 'components',
  WritingSystem: 'writingSystems',
};

/**
 * The serializer used for the change payload over JSInterop is ambiguous between camelCase and PascalCase,
 * so read every property case-insensitively. ($type is read directly — it has no case variants.)
 */
function prop(obj: unknown, key: string): unknown {
  if (!obj || typeof obj !== 'object') return undefined;
  const record = obj as Record<string, unknown>;
  const camel = key[0].toLowerCase() + key.slice(1);
  const pascal = key[0].toUpperCase() + key.slice(1);
  // Key presence, not ??, so an explicit camelCase null (e.g. a cleared reference) isn't conflated with absent.
  return camel in record ? record[camel] : record[pascal];
}

/** The `$type` discriminator of a raw change payload ('' when absent). */
export function changeType(change: unknown): string {
  if (!change || typeof change !== 'object') return '';
  return ((change as Record<string, unknown>)['$type'] as string) ?? '';
}

/** Plain text of a value that can be shown inline: a string, number, or rich string ({spans:[{text}]}). */
function displayValue(value: unknown): string | undefined {
  if (value === null || value === undefined) return undefined;
  if (typeof value === 'string') return value;
  if (typeof value === 'number' || typeof value === 'boolean') return String(value);
  const spans = prop(value, 'spans');
  if (Array.isArray(spans)) return spans.map((s) => displayValue(prop(s, 'text')) ?? '').join('');
  return undefined;
}

// An audio writing system stores a media URI (sil-media://…), never human-readable text. Mirrors the
// backend WritingSystemId.IsAudio rule: script subtag Zxxx + a private-use subtag "audio", e.g. qaa-Zxxx-x-abc-audio.
export function isAudioWs(wsId: string): boolean {
  const id = wsId.toLowerCase();
  return id.includes('-zxxx-') && /-x-(.+-)?audio(-|$)/.test(id);
}

/** A media reference stored as a field value (audio recordings, and any other sil-media resource). */
export function isMediaUri(value: string): boolean {
  return value.startsWith('sil-media:');
}

/** First non-empty NON-audio alternative of a MultiString or RichMultiString (audio values are media URIs, not text). */
function firstAlternative(multiString: unknown): string | undefined {
  if (!multiString || typeof multiString !== 'object') return undefined;
  for (const [wsId, value] of Object.entries(multiString as Record<string, unknown>)) {
    if (isAudioWs(wsId)) continue;
    const text = displayValue(value);
    if (text) return text;
  }
  return undefined;
}

/** Whether a MultiString has any audio-WS content — so an audio-only field can be summarized as "with audio". */
function hasAudioContent(multiString: unknown): boolean {
  if (!multiString || typeof multiString !== 'object') return false;
  return Object.entries(multiString as Record<string, unknown>).some(([wsId, value]) => isAudioWs(wsId) && !!displayValue(value));
}

/** The resource's own id (its EntityId), which equals the FileId in the sil-media URIs that reference it. */
function resourceIdOf(change: unknown): string | undefined {
  const id = prop(change, 'entityId');
  return typeof id === 'string' ? id : undefined;
}

/** A label from a plain string (e.g. a semantic-domain Code) or a MultiString Name. */
function labelOf(value: unknown): string | undefined {
  if (typeof value === 'string') return value || undefined;
  return firstAlternative(value);
}

/** A semantic domain's display label — code plus the first name alternative ("5.2 Food"), matching how the app shows domains. */
function semanticDomainLabel(semanticDomain: unknown): string | undefined {
  const code = labelOf(prop(semanticDomain, 'code'));
  const name = firstAlternative(prop(semanticDomain, 'name'));
  return code && name ? `${code} ${name}` : code ?? name;
}

function normalizeFieldId(entity: SummaryEntity, pathSegment: string): FieldId | undefined {
  const target = pathSegment.toLowerCase();
  // entityFieldIds typed against the SummaryEntity union widens to never[], so compare as plain strings.
  const ids = entityFieldIds(entity) as string[];
  return ids.find((id) => id.toLowerCase() === target) as FieldId | undefined;
}

function patchOpToFact(entity: SummaryEntity, op: unknown): ChangeFact | undefined {
  const path = (prop(op, 'path') as string) ?? '';
  const segments = path.split('/').filter(Boolean);
  if (!segments.length) return undefined;
  // Homograph number isn't a view field (no field config), so surface it explicitly instead of dropping to a generic patch summary.
  if (entity === 'entry' && segments[0].toLowerCase() === 'homographnumber') {
    const homograph = displayValue(prop(op, 'value'));
    return homograph === undefined ? undefined : {kind: 'setHomograph', value: homograph};
  }
  const fieldId = normalizeFieldId(entity, segments[0]);
  if (!fieldId) return undefined;
  const ws = segments[1];

  const wsAudio = ws !== undefined && isAudioWs(ws);

  const opType = ((prop(op, 'op') as string) ?? '').toLowerCase();
  // Audio fields have no readable ws code or value, so drop both and flag the fact as audio.
  if (opType === 'remove') return wsAudio ? {kind: 'clearField', entity, fieldId, audio: true} : {kind: 'clearField', entity, fieldId, ws};

  const value = displayValue(prop(op, 'value'));
  if (value === undefined) return {kind: 'changeField', entity, fieldId};
  if (wsAudio || isMediaUri(value)) return {kind: 'setField', entity, fieldId, value: '', audio: true};
  if (value === '') return {kind: 'clearField', entity, fieldId, ws};
  return {kind: 'setField', entity, fieldId, ws, value};
}

/** The untranslated label of a vocab object's field; none for the internal ones, which the preview hides too. */
export function objectFieldLabel(object: ObjectKind, field: string): ViewText | undefined {
  const rows: Record<string, DiffRow | null> = objectDiffRows[(object.charAt(0).toUpperCase() + object.slice(1)) as ObjectType];
  return Object.hasOwn(rows, field) ? rows[field]?.label : undefined;
}

/** Like {@link patchOpToFact} but for vocab objects, whose field labels come from their diff rows. */
function patchOpToObjectField(object: ObjectKind, op: unknown): ChangeFact | undefined {
  const path = (prop(op, 'path') as string) ?? '';
  const segments = path.split('/').filter(Boolean);
  if (!segments.length) return undefined;
  const field = segments[0].charAt(0).toLowerCase() + segments[0].slice(1);
  if (!objectFieldLabel(object, field)) return undefined;
  const ws = segments[1];

  const opType = ((prop(op, 'op') as string) ?? '').toLowerCase();
  if (opType === 'remove') return {kind: 'editObjectField', object, field, ws, cleared: true};

  const value = displayValue(prop(op, 'value'));
  if (value === undefined) return {kind: 'editObjectField', object, field, ws};
  if (value === '') return {kind: 'editObjectField', object, field, ws, cleared: true};
  return {kind: 'editObjectField', object, field, ws, value};
}

/**
 * ThreadStatus has no string-enum converter, so tolerate both wire shapes: numeric (sqlite-stored change
 * JSON: Open=0/Closed=1) and string (string-enum serializers elsewhere).
 */
export function isClosingThread(change: unknown): boolean {
  const status = prop(change, 'status');
  return status === 'Closed' || status === 1;
}

const READ_ONLY_LISTS = ['readOnlyEntryFields', 'readOnlySenseFields', 'readOnlyExampleFields'];

/** Handlers for non-prefixed change types, keyed by `$type`. */
const TYPED_HANDLERS: Record<string, (change: unknown) => ChangeFact[]> = {
  CreateEntryChange: (c) => [{kind: 'create', entity: 'entry', label: firstAlternative(prop(c, 'lexemeForm')) ?? firstAlternative(prop(c, 'citationForm'))}],
  CreateSenseChange: (c) => [{kind: 'create', entity: 'sense', label: firstAlternative(prop(c, 'gloss')) ?? firstAlternative(prop(c, 'definition'))}],
  CreateExampleSentenceChange: (c) => {
    const sentence = prop(c, 'sentence');
    const label = firstAlternative(sentence);
    return [{kind: 'create', entity: 'example', label, audioOnly: !label && hasAudioContent(sentence)}];
  },

  // A null id clears the part of speech; otherwise the backend resolves the assigned POS name into the fact's target.
  SetPartOfSpeechChange: (c) => prop(c, 'partOfSpeechId') == null
    ? [{kind: 'clearField', entity: 'sense', fieldId: 'partOfSpeechId'}]
    : [{kind: 'changeField', entity: 'sense', fieldId: 'partOfSpeechId'}],

  AddSemanticDomainChange: (c) => [{kind: 'addItem', entity: 'sense', fieldId: 'semanticDomains', label: semanticDomainLabel(prop(c, 'semanticDomain'))}],
  RemoveSemanticDomainChange: () => [{kind: 'removeItem', entity: 'sense', fieldId: 'semanticDomains'}],
  ReplaceSemanticDomainChange: (c) => [{kind: 'replaceItem', entity: 'sense', fieldId: 'semanticDomains', label: semanticDomainLabel(prop(c, 'semanticDomain'))}],

  AddComplexFormTypeChange: (c) => [{kind: 'addItem', entity: 'entry', fieldId: 'complexFormTypes', label: labelOf(prop(prop(c, 'complexFormType'), 'name'))}],
  RemoveComplexFormTypeChange: () => [{kind: 'removeItem', entity: 'entry', fieldId: 'complexFormTypes'}],

  AddPublicationChange: (c) => [{kind: 'addItem', entity: 'entry', fieldId: 'publishIn', label: labelOf(prop(prop(c, 'publication'), 'name'))}],
  RemovePublicationChange: () => [{kind: 'removeItem', entity: 'entry', fieldId: 'publishIn'}],
  ReplacePublicationChange: (c) => [{kind: 'replaceItem', entity: 'entry', fieldId: 'publishIn', label: labelOf(prop(prop(c, 'newPublication'), 'name'))}],

  MoveSenseToEntryChange: () => [{kind: 'moveSense'}],
  'SetParentChange:Sense': (c) => [{kind: 'senseParent', isSubsense: !!prop(c, 'parentId')}],
  MoveExampleSentenceToSenseChange: () => [{kind: 'moveExample'}],

  AddEntryComponentChange: () => [{kind: 'componentLink', action: 'add'}],

  AddVariantChange: () => [{kind: 'variantLink', action: 'add'}],
  AddVariantTypeChange: () => [{kind: 'variantType', action: 'add'}],
  RemoveVariantTypeChange: () => [{kind: 'variantType', action: 'remove'}],

  AddTranslationChange: () => [{kind: 'addItem', entity: 'example', fieldId: 'translations'}],
  RemoveTranslationChange: () => [{kind: 'removeItem', entity: 'example', fieldId: 'translations'}],
  UpdateTranslationChange: (c) => {
    // the text of a translation is the field of the example, so "/Text/en" is "/translations/en"
    const operations = prop(c, 'patch');
    const facts = (Array.isArray(operations) ? operations : []).map((op: object) =>
      patchOpToFact('example', {...op, path: String(prop(op, 'path')).replace(/^\/text(?=\/|$)/i, '/translations')})).filter((f) => f !== undefined);
    return facts.length ? facts : [{kind: 'changeField', entity: 'example', fieldId: 'translations'}];
  },
  SetFirstTranslationIdChange: () => [{kind: 'setDefaultTranslation'}],

  CreateSensePictureChange: () => [{kind: 'sensePicture', action: 'add'}],
  RemoveSensePictureChange: () => [{kind: 'sensePicture', action: 'remove'}],
  UpdateSensePictureChange: () => [{kind: 'sensePicture', action: 'update'}],
  ReorderSensePictureChange: () => [{kind: 'sensePicture', action: 'reorder'}],
  SetMainPublicationChange: () => [{kind: 'setMainPublication'}],

  CreateCommentThreadChange: () => [],
  CreateUserCommentChange: (c) => [{kind: 'comment', action: 'add', text: displayValue(prop(c, 'text'))}],
  EditUserCommentChange: (c) => [{kind: 'comment', action: 'edit', text: displayValue(prop(c, 'text'))}],
  SetCommentThreadStatusChange: (c) => [{kind: 'commentThread', action: isClosingThread(c) ? 'close' : 'reopen'}],
  SetReviewMarkChange: (c) => [{kind: 'reviewMark', action: prop(c, 'removed') ? 'remove' : 'set'}],

  CreatePartOfSpeechChange: (c) => [{kind: 'createObject', object: 'partOfSpeech', label: labelOf(prop(c, 'name'))}],
  CreateSemanticDomainChange: (c) => [{kind: 'createObject', object: 'semanticDomain', label: semanticDomainLabel(c)}],
  CreatePublicationChange: (c) => [{kind: 'createObject', object: 'publication', label: labelOf(prop(c, 'name'))}],
  CreateComplexFormType: (c) => [{kind: 'createObject', object: 'complexFormType', label: labelOf(prop(c, 'name'))}],
  CreateVariantTypeChange: (c) => [{kind: 'createObject', object: 'variantType', label: labelOf(prop(c, 'name'))}],
  CreateWritingSystemChange: (c) => [{kind: 'createObject', object: 'writingSystem', label: labelOf(prop(c, 'name'))}],
  CreateMorphTypeChange: (c) => [{kind: 'createObject', object: 'morphType', label: labelOf(prop(c, 'name'))}],
  CreateReversalEntryChange: (c) => [{kind: 'createObject', object: 'reversalEntry', label: labelOf(prop(c, 'form'))}],
  AddReversalSenseChange: () => [{kind: 'editObject', object: 'reversalEntry'}],
  RemoveReversalSenseChange: () => [{kind: 'editObject', object: 'reversalEntry'}],
  'SetParentChange:ReversalEntry': () => [{kind: 'editObject', object: 'reversalEntry'}],
  CreateCustomViewChange: (c) => [{kind: 'createObject', object: 'customView', label: labelOf(prop(c, 'name'))}],
  // The marks are left out of an edit that doesn't touch them
  EditCustomViewChange: (c) => [{
    kind: 'editObject', object: 'customView', label: labelOf(prop(c, 'name')),
    ...(READ_ONLY_LISTS.some((list) => prop(c, list)) && {readOnlyFields: true}),
  }],
  CreateCustomFieldDefinitionChange: (c) => [{kind: 'createObject', object: 'customFieldDefinition', label: displayValue(prop(c, 'label'))}],
  EditCustomFieldDefinitionChange: (c) => [{kind: 'editObject', object: 'customFieldDefinition', label: displayValue(prop(c, 'label'))}],
  'SetCustomFieldText:Entry': customFieldTextFact,
  'SetCustomFieldText:Sense': customFieldTextFact,
  'SetCustomFieldText:ExampleSentence': customFieldTextFact,
  // An assignment with another id is for somebody that only a later version knows
  SetViewAssignmentChange: (c) => prop(c, 'entityId') === EVERYONE_VIEW_ASSIGNMENT_ID
    ? [{kind: 'setDefaultView', viewId: (prop(c, 'viewId') as string | null) ?? undefined}]
    : [{kind: 'editObject', object: 'viewAssignment'}],
  CreatePluginChange: (c) => [{kind: 'createObject', object: 'plugin', label: labelOf(prop(c, 'name'))}],
  EditPluginChange: (c) => [{kind: 'editObject', object: 'plugin', label: labelOf(prop(c, 'name'))}],
};

/** The `$type`s with a purpose-built handler — exported so the coverage test can assert each is a real generated change type (a handler must not outlive the backend type it decodes). */
export const explicitlyHandledChangeTypes: readonly string[] = Object.keys(TYPED_HANDLERS);

function customFieldTextFact(change: unknown): ChangeFact[] {
  const ws = displayValue(prop(change, 'ws'));
  const value = displayValue(prop(change, 'text'));
  const audio = !!ws && isAudioWs(ws);
  if (!value) return [{kind: 'customFieldText', action: 'clear', ...(audio ? {audio} : {ws})}];
  if (audio || isMediaUri(value)) return [{kind: 'customFieldText', action: 'set', audio: true}];
  return [{kind: 'customFieldText', action: 'set', ws, value}];
}

function jsonPatchFacts(suffix: string, change: unknown): ChangeFact[] {
  const entity = mainEntity(suffix);
  if (entity) {
    const operations = prop(change, 'patchDocument');
    // Undelete.cs brings a deleted object back by clearing DeletedAt
    if (Array.isArray(operations) && operations.some((op) => prop(op, 'path') === '/DeletedAt' && !prop(op, 'value'))) {
      return [entity === 'entry' ? {kind: 'restoreEntry'} : {kind: 'restorePart', entity}];
    }
    const facts = Array.isArray(operations)
      ? operations.map((op) => patchOpToFact(entity, op)).filter((f): f is ChangeFact => f !== undefined)
      : [];
    return facts.length ? facts : [{kind: 'edit', entity}];
  }
  if (suffix === 'Variant') return [{kind: 'variantLink', action: 'change'}];
  const object = objectKind(suffix);
  if (object) {
    const operations = prop(change, 'patchDocument');
    const facts = Array.isArray(operations)
      ? operations.map((op) => patchOpToObjectField(object, op)).filter((f): f is ChangeFact => f !== undefined)
      : [];
    return facts.length ? facts : [{kind: 'editObject', object}];
  }
  return [{kind: 'unknown'}];
}

function deleteFacts(suffix: string): ChangeFact[] {
  const entity = mainEntity(suffix);
  if (entity) return [{kind: 'delete', entity}];
  if (suffix === 'ComplexFormComponent') return [{kind: 'componentLink', action: 'remove'}];
  if (suffix === 'Variant') return [{kind: 'variantLink', action: 'remove'}];
  if (suffix === 'UserComment') return [{kind: 'comment', action: 'delete'}];
  if (suffix === 'CommentThread') return [{kind: 'commentThread', action: 'delete'}];
  const object = objectKind(suffix);
  if (object) return [{kind: 'deleteObject', object}];
  return [{kind: 'unknown'}];
}

/** Without a file type (a deletion never has one) it counts as a recording. */
function mediaResourceFact(action: 'add' | 'delete' | 'upload' | 'update', change: unknown): ChangeFact {
  const mimeType = displayValue(prop(prop(change, 'metadata'), 'mimeType'));
  return {kind: 'mediaResource', action, resourceId: resourceIdOf(change), audio: !mimeType || mimeType.startsWith('audio/')};
}

/** The project's writing systems, in their order */
export type ProjectWsIds = Record<'vernacular' | 'analysis', readonly string[]>;

const NAMED_IN_VERNACULAR = ['CreateEntryChange', 'CreateExampleSentenceChange'];

/** A change lists the alternatives of a text by their code. Puts the project's first writing system first, so that a label shows that one. */
function inOrder(value: unknown, wsIds: readonly string[]): unknown {
  if (!value || typeof value !== 'object') return value;
  if (Array.isArray(value)) return value.map((item) => inOrder(item, wsIds));
  function rank(key: string) {
    const index = wsIds.indexOf(key);
    return index < 0 ? wsIds.length : index;
  }
  return Object.fromEntries(Object.entries(value).toSorted(([a], [b]) => rank(a) - rank(b)).map(([key, item]) => [key, inOrder(item, wsIds)]));
}

/**
 * Describes everything a single change did. A JSON-patch change yields one fact per operation.
 * @param wsIds for labels
 */
export function describeChange(changeEntity: IChangeEntity, wsIds: ProjectWsIds = {vernacular: [], analysis: []}): ChangeFact[] {
  const type = changeType(changeEntity.change);
  const change = inOrder(changeEntity.change, NAMED_IN_VERNACULAR.includes(type) ? [...wsIds.vernacular, ...wsIds.analysis] : [...wsIds.analysis, ...wsIds.vernacular]);

  if (type === 'create:remote-resource' || type === 'create:pendingUpload') return [mediaResourceFact('add', change)];
  if (type === 'uploaded:RemoteResource') return [mediaResourceFact('upload', change)];
  if (type === 'delete:RemoteResource') return [mediaResourceFact('delete', change)];
  if (type === 'set:remote-resource-metadata') return [mediaResourceFact('update', change)];
  if (type.startsWith('jsonPatch:')) return jsonPatchFacts(type.slice('jsonPatch:'.length), change);
  if (type.startsWith('delete:')) return deleteFacts(type.slice('delete:'.length));
  if (type.startsWith('DeleteWithMerged:')) {
    return deleteFacts(type.slice('DeleteWithMerged:'.length)).map(fact => fact.kind === 'delete' ? {...fact, withMerged: true} : fact);
  }
  if (type.startsWith('Merge:') || type.startsWith('UndoMerge:')) {
    const [verb, suffix] = type.split(':');
    const entity = mainEntity(suffix);
    if (entity) return [{kind: 'merge', entity, ...(verb === 'UndoMerge' ? {undo: true} : {})}];
  }
  if (type.startsWith('SetOrderChange:')) {
    const collection = ORDER_COLLECTION[type.slice('SetOrderChange:'.length)];
    if (type === 'SetOrderChange:ReversalEntry') return [{kind: 'editObject', object: 'reversalEntry'}];
    return collection ? [{kind: 'reorder', collection}] : [{kind: 'unknown'}];
  }

  const handler = TYPED_HANDLERS[type];
  return handler ? handler(change) : [{kind: 'unknown'}];
}


/** A change fact paired with the names the backend resolved for its change (from the activity payload). */
export interface ChangeFactWithInfo {
  fact: ChangeFact;
  info?: IActivityChangeInfo;
}

function factsWithInfo(change: IChangeEntity, info: IActivityChangeInfo | undefined, wsIds?: ProjectWsIds): ChangeFactWithInfo[] {
  return describeChange(change, wsIds).map((fact) => ({fact, info}));
}

/** What a summary line leads with, before its verb phrase. */
export interface SubjectLead {
  entry?: IActivityEntryName;
  /** Rendered after a "›" connector */
  sense?: IActivitySenseName;
  /** A sense of an entry with no headword, rendered without a connector */
  bareSense?: IActivitySenseName;
}

/**
 * The entry and sense a non-self-naming line leads with. Under an entry-group header (`grouped`) the header
 * already names the entry, so only the sense remains. An unnamed, unnumbered sense only shows (as "Untitled")
 * when the fact is about the sense itself.
 */
export function subjectLead(fact: ChangeFact, info: IActivityChangeInfo | undefined, grouped: boolean): SubjectLead | undefined {
  const sense = info?.sense;
  const entry = info?.entry?.headword ? info.entry : undefined;
  if (!entry) return sense?.label ? {bareSense: sense} : undefined;
  // A sense create names the parent entry; the new sense is the target
  const senseLevel = 'entity' in fact && fact.entity !== 'entry' && fact.kind !== 'create';
  const showSense = !!sense && (!!sense.label || !!sense.number || senseLevel);
  const lead: SubjectLead = {entry: grouped ? undefined : entry, sense: showSense ? sense : undefined};
  return lead.entry || lead.sense ? lead : undefined;
}

/** All change facts across a commit, each paired with its resolved subject. `changeInfo` is parallel to `changes` by index. */
export function describeActivity(
  changes: readonly IChangeEntity[],
  changeInfo?: readonly IActivityChangeInfo[],
): ChangeFactWithInfo[] {
  return changes.flatMap((change, index) => factsWithInfo(change, changeInfo?.[index]));
}

/** Facts that share a owning entry, so the headword can render once as a group header. */
export interface EntryGroup {
  /** The header's entry. Undefined when the facts have no owning entry or it has no headword. */
  entry?: IActivityEntryName;
  /**
   * The owning entry's own create/delete/merge fact, promoted out of `facts`: it's the group's main event, and its
   * sentence already names the entry, so rendering it as the header line avoids repeating the headword.
   */
  lead?: ChangeFactWithInfo;
  facts: ChangeFactWithInfo[];
}

function isOwningEntryLifecycle(entry: ChangeFactWithInfo): boolean {
  return (entry.fact.kind === 'create' || entry.fact.kind === 'delete' || entry.fact.kind === 'merge') && entry.fact.entity === 'entry';
}

/**
 * Group a commit's facts by the entry tree they touch (`info.entry`), across the whole commit — a fact
 * rejoins its entry's group even when another entry's change interleaves. Group order is first occurrence;
 * fact order within a group is unchanged. The owning entry's own create/delete/merge becomes the group's `lead`.
 * Facts with no owning entry (vocab objects, media, generic) never group — their sentences are self-naming
 * — so each stands alone in its own headerless group.
 */
export function groupByOwningEntry(entries: readonly ChangeFactWithInfo[]): EntryGroup[] {
  const groups: EntryGroup[] = [];
  const byRoot = new Map<string, EntryGroup>();
  for (const entry of entries) {
    const owningEntry = entry.info?.entry;
    if (!owningEntry) {
      groups.push({facts: [entry]});
      continue;
    }
    let group = byRoot.get(owningEntry.id);
    if (!group) {
      group = {entry: owningEntry.headword ? owningEntry : undefined, facts: []};
      byRoot.set(owningEntry.id, group);
      groups.push(group);
    }
    if (!group.lead && isOwningEntryLifecycle(entry)) group.lead = entry;
    else group.facts.push(entry);
  }
  return groups;
}

/** The broad kind of a change, for the gutter glyph on each fact line (fast visual grepping down a commit). */
export type FactCategory = 'added' | 'removed' | 'changed' | 'reordered' | 'other';

export function factCategory(fact: ChangeFact): FactCategory {
  switch (fact.kind) {
    case 'create':
    case 'restoreEntry':
    case 'restorePart':
    case 'addItem':
    case 'createObject':
    case 'bulkCreate':
      return 'added';
    case 'delete':
    case 'deleteObject':
    case 'clearField':
    case 'removeItem':
      return 'removed';
    case 'setField':
    case 'setHomograph':
    case 'changeField':
    case 'replaceItem':
    case 'edit':
    case 'editObject':
    case 'editObjectField':
    case 'moveSense':
    case 'senseParent':
    case 'moveExample':
    case 'setDefaultTranslation':
    case 'setMainPublication':
    case 'merge':
      return 'changed';
    case 'reorder':
      return 'reordered';
    case 'componentLink':
    case 'variantLink':
      return fact.action === 'add' ? 'added' : fact.action === 'remove' ? 'removed' : 'changed';
    case 'comment':
      return fact.action === 'add' ? 'added' : fact.action === 'delete' ? 'removed' : 'changed';
    case 'customFieldText':
      return fact.action === 'clear' ? 'removed' : 'changed';
    case 'setDefaultView':
      return fact.viewId ? 'changed' : 'removed';
    case 'commentThread':
      return fact.action === 'delete' ? 'removed' : 'changed';
    case 'reviewMark':
      return fact.action === 'remove' ? 'removed' : 'added';
    case 'variantType':
    case 'sensePicture':
      return fact.action === 'add' ? 'added' : fact.action === 'remove' ? 'removed' : fact.action === 'reorder' ? 'reordered' : 'changed';
    case 'mediaResource':
      return fact.action === 'delete' ? 'removed' : fact.action === 'update' ? 'changed' : 'added';
    default:
      return 'other';
  }
}

/**
 * Row-level change-kind badge for a commit: shape is the category, colour is reserved for `structural`
 * facts. Only a commit that summarizes to exactly ONE fact gets a badge — that covers single changes and
 * bulk creates. A multi-change commit (including a one-entry creation tree) has no single kind — its
 * per-fact glyphs classify each line instead — so it gets none.
 */
export type CommitBadge = {category: Exclude<FactCategory, 'other'>; structural: boolean};

export function commitBadge(summary: {entries: ChangeFactWithInfo[]; remaining: number}): CommitBadge | undefined {
  if (summary.entries.length !== 1 || summary.remaining > 0) return undefined;
  const fact = summary.entries[0].fact;
  const category = factCategory(fact);
  if (category === 'other') return undefined;
  return {category, structural: isStructuralFact(fact)};
}

// Structural = a whole entity created or destroyed (entry/sense/vocab object/import batch). An example
// sentence is content within a sense — like a field value — so its create/delete stays uncoloured.
function isStructuralFact(fact: ChangeFact): boolean {
  switch (fact.kind) {
    case 'create':
    case 'delete':
    case 'restorePart':
      return fact.entity !== 'example';
    case 'createObject':
    case 'deleteObject':
    case 'restoreEntry':
    case 'bulkCreate':
      return true;
    default:
      return false;
  }
}

/** Create change types whose commits collapse to a count when batched ("Created 100 semantic domains"). */
const BULK_CREATE_NOUNS: Record<string, BulkNoun> = {
  CreateEntryChange: 'entries',
  CreateSenseChange: 'senses',
  CreateExampleSentenceChange: 'examples',
  CreatePartOfSpeechChange: 'partsOfSpeech',
  CreateSemanticDomainChange: 'semanticDomains',
  CreatePublicationChange: 'publications',
  CreateComplexFormType: 'complexFormTypes',
  CreateVariantTypeChange: 'variantTypes',
  CreateMorphTypeChange: 'morphTypes',
  CreateWritingSystemChange: 'writingSystems',
  CreateReversalEntryChange: 'reversalEntries',
  CreateCustomViewChange: 'customViews',
  CreateCustomFieldDefinitionChange: 'customFields',
  CreatePluginChange: 'plugins',
};

/** Whether every change in the commit is on the same single entry tree (its owning entry resolved and identical). */
function allSameRoot(changeInfo?: readonly IActivityChangeInfo[]): boolean {
  const root = changeInfo?.[0]?.entry?.id;
  return !!root && !!changeInfo && changeInfo.every((ci) => ci.entry?.id === root);
}

/**
 * Recognises a whole commit of same-type creations across many entities (import / sync batch) —
 * "Created N entries" — without parsing every change. Driven by cheap signals the commit already carries
 * (distinct change-type keys, per-change root ids, count), so a 100-change sync commit costs nothing to classify.
 */
export function recognizeBulkCreate(
  changes: readonly IChangeEntity[],
  changeInfo: readonly IActivityChangeInfo[] | undefined,
  changeTypes: readonly string[],
): ChangeFactWithInfo | null {
  if (changes.length <= 1) return null;
  const noun = changeTypes.length === 1 ? BULK_CREATE_NOUNS[changeTypes[0]] : undefined;
  if (noun && !allSameRoot(changeInfo)) {
    return {fact: {kind: 'bulkCreate', noun, count: changes.length}};
  }
  return null;
}

/**
 * Facts for as many leading changes as fit the fact budget, plus how many changes were left off (for
 * "+N more changes"). Changes are whole units: the change that fills the budget still contributes all its
 * facts (so a many-op patch is never half-rendered), and `remaining` counts entire unrendered changes.
 */
export function describeActivityCapped(
  changes: readonly IChangeEntity[],
  changeInfo: readonly IActivityChangeInfo[] | undefined,
  maxFacts: number,
  wsIds?: ProjectWsIds,
): {entries: ChangeFactWithInfo[]; remaining: number} {
  const entries: ChangeFactWithInfo[] = [];
  let consumed = 0;
  while (consumed < changes.length && entries.length < maxFacts) {
    entries.push(...factsWithInfo(changes[consumed], changeInfo?.[consumed], wsIds));
    consumed++;
  }
  return {entries, remaining: changes.length - consumed};
}

// Fact budget per commit row before the rest collapse to "+N more changes". Small — the row identifies a
// commit, the detail pane inspects it. Each fact line is CSS-clamped to 2 lines (ActivityView's factLine),
// so this budget bounds row height without measuring rendered text.
export const ROW_FACT_CAP = 6;

function restoreFact(type: string): ChangeFact {
  if (type === 'jsonPatch:Sense') return {kind: 'restorePart', entity: 'sense'};
  if (type === 'jsonPatch:ExampleSentence') return {kind: 'restorePart', entity: 'example'};
  return {kind: 'restoreEntry'};
}

/**
 * Bounded summary of a commit for one row of the activity list. A bulk create collapses to a single counted
 * line; any other commit lists its leading changes until the fact budget fills, with the rest counted — an
 * entry- or sense-creation commit is NOT collapsed, so it renders grouped under its entry header exactly
 * like the same tree inside a bigger commit. A restore is one line: the parts came back with the entry. Never parses more changes than it shows.
 */
export function summarizeActivity(activityChanges: readonly IActivityChange[], metadata?: ICommitMetadata, wsIds?: ProjectWsIds): {entries: ChangeFactWithInfo[]; remaining: number} {
  const restoredId = metadata?.extraMetadata[RESTORED_ENTRY_KEY];
  const restored = restoredId && activityChanges.find((c) => c.entity.entityId === restoredId);
  if (restored) return {entries: [{fact: restoreFact(changeType(restored.entity.change)), info: restored.info}], remaining: 0};
  // It moves what it brings back to where that is already, see EntryRestoreService
  if (restoredId) activityChanges = activityChanges.filter((c) => !['MoveSenseToEntryChange', 'MoveExampleSentenceToSenseChange'].includes(changeType(c.entity.change)));
  const changes = activityChanges.map((c) => c.entity);
  const changeInfo = activityChanges.map((c) => c.info);
  const changeTypes = [...new Set(changes.map((c) => changeType(c.change)))];
  const bulk = recognizeBulkCreate(changes, changeInfo, changeTypes);
  if (bulk) return {entries: [bulk], remaining: 0};
  return describeActivityCapped(changes, changeInfo, ROW_FACT_CAP, wsIds);
}
