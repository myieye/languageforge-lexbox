import {WritingSystemType, type ICustomFieldDefinition, type ICustomFieldValues, type IRichMultiString, type IRichString, type IViewWritingSystem, type IWritingSystem} from '$lib/dotnet-types';
import type {EntityType} from './entity-config';
import type {View} from './view-data';

/** A custom field's id in a view, which is stored. A bare definition id can start with a digit, which CSS doesn't take as a grid area. */
export type CustomFieldId = `custom-${string}`;

/** A text field that the project defined in FieldWorks. Its label is the project's own, so it's never translated. */
export interface CustomField {
  fieldId: CustomFieldId;
  /** The definition's id, the key of the values */
  id: string;
  entity: EntityType;
  label: string;
  /** FieldWorks's internal name, which stays when the field is renamed */
  name: string;
  help?: string;
  /** One text in any one writing system, instead of one per writing system */
  single: boolean;
  /** The writing systems FieldWorks offers, or the ones it picks the first of for a single text */
  ws: 'analysis' | 'vernacular' | 'analysis-vernacular' | 'vernacular-analysis';
  /** False: FieldWorks may have texts that aren't here yet, so the field isn't really empty */
  valuesAreSynced: boolean;
}

export interface WithCustomFields {
  customFields?: ICustomFieldValues;
}

/* eslint-disable-next-line @typescript-eslint/naming-convention -- FieldWorks's class names */
const ENTITIES: Partial<Record<string, EntityType>> = {LexEntry: 'entry', LexSense: 'sense', LexExampleSentence: 'example'};
const SINGLE_TEXT = 'String';
const TEXT_TYPES = [SINGLE_TEXT, 'MultiUnicode', 'MultiString'];
// liblcm's WritingSystemServices.kws*, pinned by CustomFieldTests in FwDataMiniLcmBridge.Tests
const WS_SELECTORS: Partial<Record<number, CustomField['ws']>> = {
  [-1]: 'analysis',
  [-2]: 'vernacular',
  [-3]: 'analysis',
  [-4]: 'vernacular',
  [-5]: 'analysis-vernacular',
  [-6]: 'vernacular-analysis',
};

export function customFieldId(definitionId: string): CustomFieldId {
  return `custom-${definitionId}`;
}

export function isCustomFieldId(fieldId: string): fieldId is CustomFieldId {
  return fieldId.startsWith('custom-');
}

/** The text fields, by label */
export function toCustomFields(definitions: readonly ICustomFieldDefinition[]): CustomField[] {
  return definitions
    .filter(isText)
    .flatMap((definition) => {
      const entity = ENTITIES[definition.class];
      if (!entity) return [];
      const {id, name, help, type, wsSelector, valuesAreSynced} = definition;
      return {
        fieldId: customFieldId(id), id, entity, label: definition.label || name, name, help, valuesAreSynced,
        single: type === SINGLE_TEXT,
        ws: WS_SELECTORS[wsSelector] ?? 'analysis',
      };
    })
    .toSorted((a, b) => a.label.localeCompare(b.label) || a.name.localeCompare(b.name) || a.id.localeCompare(b.id));
}

/** Labels of the fields whose values are never synced, such as dates and lists */
export function onlyInFieldWorks(definitions: readonly ICustomFieldDefinition[], entity: EntityType): string[] {
  return definitions
    .filter((definition) => !isText(definition) && ENTITIES[definition.class] === entity)
    .map((definition) => definition.label || definition.name)
    .toSorted((a, b) => a.localeCompare(b));
}

/** What else to say about a field in a list: what it's for, or its name in FieldWorks if another one has the same label */
export function fieldHint(field: CustomField, fields: CustomField[]): string | undefined {
  return fields.some((other) => other !== field && other.label === field.label) ? field.name : field.help;
}

function isText(definition: ICustomFieldDefinition): boolean {
  return TEXT_TYPES.includes(definition.type);
}

/** A view field's value, wherever the model keeps it */
export function fieldValue(model: object | undefined, fieldId: string): unknown {
  if (isCustomFieldId(fieldId)) return customTexts(model, fieldId);
  return (model as Record<string, unknown> | undefined)?.[fieldId];
}

export function customTexts(object: WithCustomFields | undefined, fieldId: CustomFieldId): IRichMultiString | undefined {
  return object?.customFields?.texts[fieldId.slice('custom-'.length)];
}

export function hasCustomText(object: WithCustomFields | undefined, fieldId: CustomFieldId): boolean {
  return Object.values(customTexts(object, fieldId) ?? {}).some(hasText);
}

function hasText(text: IRichString | undefined): text is IRichString {
  return !!text?.spans.some((span) => span.text);
}

/**
 * What a field's texts are after an edit in one writing system: without empty ones, as the backend keeps them.
 * A single text replaces the one in another writing system, and is filed under the one it starts in.
 */
export function withText(field: Pick<CustomField, 'single'>, texts: IRichMultiString, wsId: string, text: IRichString | undefined): IRichMultiString {
  if (field.single) {
    const startsIn = text?.spans.find((span) => span.text)?.ws ?? wsId;
    return hasText(text) ? {[startsIn]: text} : {};
  }
  return Object.fromEntries(Object.entries({...texts, [wsId]: text}).filter(([, value]) => hasText(value))) as IRichMultiString;
}

/** Empty texts remove the field, as in the backend */
export function setCustomTexts(object: WithCustomFields, fieldId: CustomFieldId, texts: IRichMultiString): void {
  const id = fieldId.slice('custom-'.length);
  object.customFields ??= {texts: {}};
  if (Object.keys(texts).length) object.customFields.texts[id] = texts;
  else delete object.customFields.texts[id];
}

/** The project's writing systems by kind, the first of a kind being its default */
interface ProjectWritingSystems {
  analysis: IWritingSystem[];
  vernacular: IWritingSystem[];
}

/**
 * The writing systems to show a field in. `unlisted` ones hold text, but the project doesn't list them.
 * `heldWs` is where a single text was before the user cleared it.
 */
export function customFieldWritingSystems(field: Pick<CustomField, 'single' | 'ws'>, texts: IRichMultiString,
  project: ProjectWritingSystems, view: Pick<View, 'vernacular' | 'analysis'>, heldWs?: string): {listed: IWritingSystem[]; unlisted: string[]} {
  const all = unique([...project.vernacular, ...project.analysis]);
  const used = Object.keys(texts).filter((wsId) => hasText(texts[wsId]));
  const unlisted = used.filter((wsId) => !all.some((ws) => ws.wsId === wsId));
  const kinds = field.ws.split('-') as (keyof ProjectWritingSystems)[];

  if (field.single) {
    // Whatever the view hides: a new text replaces the one in another language, so that one has to be on screen
    if (unlisted.length) return {listed: [], unlisted};
    const ofKind = kinds.flatMap((kind) => project[kind]);
    const ws = all.find((ws) => ws.wsId === (used[0] ?? heldWs)) ?? ofKind.find((ws) => !ws.isAudio) ?? ofKind[0];
    return {listed: ws ? [ws] : [], unlisted};
  }

  const shown = {
    analysis: inView(project.analysis, view.analysis),
    vernacular: inView(project.vernacular, view.vernacular),
  };
  const others = [...shown.vernacular, ...shown.analysis].filter((ws) => used.includes(ws.wsId));
  return {listed: unique([...kinds.flatMap((kind) => shown[kind]), ...others]), unlisted};
}

/** To show texts in a writing system that the project doesn't list */
export function unlistedWritingSystem(wsId: string): IWritingSystem {
  return {id: wsId, wsId, name: wsId, abbreviation: wsId, font: '', exemplars: [], isAudio: false, type: WritingSystemType.Analysis};
}

function inView(writingSystems: IWritingSystem[], selection: IViewWritingSystem[] | undefined): IWritingSystem[] {
  return selection ? writingSystems.filter((ws) => selection.some(({wsId}) => wsId === ws.wsId)) : writingSystems;
}

function unique(writingSystems: IWritingSystem[]): IWritingSystem[] {
  return writingSystems.filter((ws, i) => writingSystems.findIndex((other) => other.wsId === ws.wsId) === i);
}
