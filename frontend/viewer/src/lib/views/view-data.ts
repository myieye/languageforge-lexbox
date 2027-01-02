import type {CustomFieldId} from './custom-fields';
import type {EntityType, EntryFieldId, ExampleFieldId, FieldId, SenseFieldId, ViewFieldId} from './entity-config';

import {ViewBase, type ICustomView, type IViewField} from '$lib/dotnet-types';
import type {Merge} from 'type-fest';

export interface TypedViewField<T extends FieldId> extends IViewField {
  fieldId: T;
  show: boolean;
  /** Only on an entry, sense or example that has text in it */
  onlyWithText?: boolean;
}

export type View = Merge<Omit<ICustomView, 'deletedAt'>, {
  // The project's custom fields come after the built-in ones
  entryFields: TypedViewField<EntryFieldId | CustomFieldId>[];
  senseFields: TypedViewField<SenseFieldId | CustomFieldId>[];
  exampleFields: TypedViewField<ExampleFieldId | CustomFieldId>[];
}>;

export interface RootView extends View {
  root: true;
}

export interface CustomView extends View {
  custom: true;
}

export function isCustomView(view: View): view is CustomView {
  return 'custom' in view;
}

export type Overrides = Pick<Partial<View>, 'vernacular' | 'analysis' | 'senseFields' | 'exampleFields'>;

/** Convert a field array to a record keyed by fieldId, for template lookups. */
export function fieldRecord<T extends FieldId>(fields: TypedViewField<T>[]): Partial<Record<T, TypedViewField<T>>> {
  return Object.fromEntries(fields.map(f => [f.fieldId, f])) as Partial<Record<T, TypedViewField<T>>>;
}

export function showsField(view: View, fieldId: FieldId): boolean {
  const fields: TypedViewField<FieldId>[] = [...view.entryFields, ...view.senseFields, ...view.exampleFields];
  return fields.some(f => f.fieldId === fieldId && f.show);
}

/** The view shows the field without letting it be edited. It guides people, it isn't a permission */
export function isReadOnlyIn(view: View, fieldId: FieldId | undefined): boolean {
  const fields: TypedViewField<FieldId>[] = [...view.entryFields, ...view.senseFields, ...view.exampleFields];
  return fields.some(f => f.fieldId === fieldId && f.isReadOnly);
}

/** Then adding, moving and deleting what has these fields isn't offered either */
export function isAllReadOnly(fields: TypedViewField<FieldId>[]): boolean {
  const shown = fields.filter(f => f.show);
  return shown.length > 0 && shown.every(f => f.isReadOnly);
}

/** For something new: read-only fields protect what is there, and a new object may need them */
export function withoutReadOnly<T extends FieldId>(fields: TypedViewField<T>[]): TypedViewField<T>[] {
  return fields.map(f => ({...f, isReadOnly: false}));
}

/** The fields, read-only where the others are */
export function withReadOnlyOf<T extends FieldId>(fields: TypedViewField<T>[], others: TypedViewField<T>[]): TypedViewField<T>[] {
  return fields.map(f => ({...f, isReadOnly: others.some(o => o.fieldId === f.fieldId && o.isReadOnly)}));
}

interface BuiltInFieldView {
  show: boolean;
  order: number;
}
type BuiltInEntityFields<T extends EntityType> = {[F in ViewFieldId<T>]: BuiltInFieldView};
type BuiltInFieldsView = {[T in EntityType]: BuiltInEntityFields<T>};

export const FW_LITE_VIEW: RootView = {
  root: true,
  id: ViewBase.FwLite,
  name: 'FieldWorks Lite',
  base: ViewBase.FwLite,
  ...builtInFieldsToViewFields({
    entry: {
      lexemeForm: {show: true, order: 1},
      morphType: {show: false, order: 2},
      citationForm: {show: true, order: 3},
      complexForms: {show: true, order: 4},
      complexFormTypes: {show: false, order: 5},
      components: {show: true, order: 6},
      variantOf: {show: true, order: 7},
      variants: {show: true, order: 8},
      literalMeaning: {show: false, order: 9},
      note: {show: true, order: 10},
      publishIn: {show: false, order: 11},
    },
    sense: {
      gloss: {show: true, order: 1},
      definition: {show: true, order: 2},
      partOfSpeechId: {show: true, order: 3},
      semanticDomains: {show: true, order: 4},
      pictures: {show: true, order: 5},
    },
    example: {
      sentence: {show: true, order: 1},
      translations: {show: true, order: 2},
      reference: {show: false, order: 3},
    },
  }),
};

export const FW_CLASSIC_VIEW: RootView = {
  root: true,
  id: ViewBase.FieldWorks,
  name: 'FieldWorks Classic',
  base: ViewBase.FieldWorks,
  entryFields: FW_LITE_VIEW.entryFields.map(field => ({...field, show: true})),
  senseFields: FW_LITE_VIEW.senseFields.map(field => ({...field, show: true})),
  exampleFields: FW_LITE_VIEW.exampleFields.map(field => ({...field, show: true})),
};

export const BUILT_IN_VIEWS = [FW_LITE_VIEW, FW_CLASSIC_VIEW] as const;

function builtInFieldsToViewFields(fields: BuiltInFieldsView): Pick<View, 'entryFields' | 'senseFields' | 'exampleFields'> {
  return {
    entryFields: builtInEntityFieldsToViewFields(fields.entry),
    senseFields: builtInEntityFieldsToViewFields(fields.sense),
    exampleFields: builtInEntityFieldsToViewFields(fields.example),
  };
}

function builtInEntityFieldsToViewFields<T extends EntityType>(entityFields: BuiltInEntityFields<T>): TypedViewField<ViewFieldId<T> & FieldId>[] {
  return (Object.entries(entityFields) as [ViewFieldId<T>, BuiltInFieldView][])
    .toSorted(([, a], [, b]) => a.order - b.order)
    .map(([fieldId, config]) => ({fieldId: fieldId as ViewFieldId<T> & FieldId, show: config.show}));
}
