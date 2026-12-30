import {createContext} from 'svelte';
import {ViewBase, type ICustomView, type IViewField} from '$lib/dotnet-types';
import {useCustomViewService, type CustomViewService} from '$project/data/custom-view-service.svelte';
import {useCustomFieldService, type CustomFieldService} from '$project/data/custom-field-service.svelte';
import {BUILT_IN_VIEWS, FW_CLASSIC_VIEW, FW_LITE_VIEW, type CustomView, type RootView, type TypedViewField, type View} from './view-data';
import {isCustomFieldId, type CustomField, type CustomFieldId} from './custom-fields';
import type {EntityType, FieldId} from './entity-config';
import {startView} from '$lib/first-start/start-view.svelte';
import {type ProjectStorage, useProjectStorage} from '$lib/storage/project-storage.svelte';

const [getViewService, setViewService] = createContext<ViewService>();

export function initViewService(options?: {persist?: boolean}): ViewService {
  const projectStorage = useProjectStorage();
  const service = new ViewService(useCustomViewService(), useCustomFieldService(), projectStorage, options);
  setViewService(service);
  return service;
}

export function useViewService(): ViewService {
  return getViewService();
}

export class ViewService {
  #customViewService: CustomViewService;
  #customFieldService: CustomFieldService;
  #projectStorage: ProjectStorage;
  /** Persisted ID enables correct lazy initialization of async-loaded custom views. */
  #selectedId = $state<string | null>(null);
  /** Transient override view (e.g. from OverrideFields), not in the views list. */
  #override = $state<View | null>(null);
  #persist: boolean;

  views: View[] = $derived.by(() => ([
    ...BUILT_IN_VIEWS.map(v => withCustomFields(v, this.#customFieldService.current)),
    ...this.#customViewService.current.map(v => fromApiCustomView(v, this.#customFieldService.current)),
  ]));

  currentView: View = $derived.by(() => {
    if (this.#override) return this.#override;
    const id = this.#selectedId || this.#projectStorage.currentView.current;
    return this.views.find(v => v.id === id)
      ?? this.views.find(v => v.id === String(startView.view))
      ?? this.views[0];
  });

  rootView: RootView = $derived.by(() => withCustomFields(
    this.currentView.base === ViewBase.FieldWorks ? FW_CLASSIC_VIEW : FW_LITE_VIEW,
    this.#customFieldService.current,
  ));

  constructor(customViewService: CustomViewService, customFieldService: CustomFieldService, projectStorage: ProjectStorage, options?: {persist?: boolean}) {
    this.#customViewService = customViewService;
    this.#customFieldService = customFieldService;
    this.#persist = options?.persist ?? true;
    this.#projectStorage = projectStorage;
  }

  /** Select a view from the known views list by ID. */
  selectView(viewId: string): void {
    const view = this.views.find(v => v.id === viewId);
    if (!view) {
      throw new Error(`Cannot select view with id ${viewId} - not found in views list.`);
    }

    this.#override = null;
    this.#selectedId = viewId;
    if (this.#persist) {
      void startView.answer(view);
      void this.#projectStorage.currentView.set(viewId);
    }
  }

  /** Set a transient override view that isn't in the views list. */
  overrideView(view: View): void {
    this.#override = view;
  }
}

/** A sense's complex forms aren't a view field: they show with the entry's */
export function showsSenseComplexForms(view: View): boolean {
  return view.entryFields.some((field) => field.fieldId === 'complexForms' && field.show);
}

export function hasVisibleFields(fields: TypedViewField<FieldId>[]): boolean {
  return fields.some((field) => field.show);
}

/**
 * Returns a string that can be used as a grid-template-areas value for a grid with the given fields, ordered based on the current view.
 * looks like `"lexemeForm lexemeForm lexemeForm" "citationForm citationForm citationForm" "literalMeaning literalMeaning literalMeaning"` etc. each group of fields in quotes is a row.
 * there are 3 columns for each row and one field per row so the field name is repeated 3 times.
 */
export function objectTemplateAreas(fields: {fieldId: string; show: boolean}[]): string {
  return fields
    .filter((field) => field.show)
    .map((field) => `"${field.fieldId} ${field.fieldId} ${field.fieldId}"`)
    .join(' ');
}

/** Classic shows every custom field, and Lite only the ones with text, so that a project with many doesn't fill the screen. */
function withCustomFields(view: RootView, customFields: CustomField[]): RootView {
  const onlyWithText = view.base === ViewBase.FwLite;
  function fields(entity: EntityType): TypedViewField<CustomFieldId>[] {
    return customFields.filter(f => f.entity === entity)
      .map(({fieldId, valuesAreSynced}) => ({fieldId, show: valuesAreSynced, onlyWithText}));
  }
  return {
    ...view,
    entryFields: [...view.entryFields, ...fields('entry')],
    senseFields: [...view.senseFields, ...fields('sense')],
    exampleFields: [...view.exampleFields, ...fields('example')],
  };
}

function fromApiCustomView(customView: ICustomView, customFields: CustomField[]): CustomView {
  const baseView = structuredClone(customView.base === ViewBase.FieldWorks ? FW_CLASSIC_VIEW : FW_LITE_VIEW);
  return {
    ...customView,
    custom: true,
    entryFields: [...resolveViewFields(customView.entryFields, baseView.entryFields), ...resolveCustomFields('entry', customView.entryFields, customFields)],
    senseFields: [...resolveViewFields(customView.senseFields, baseView.senseFields), ...resolveCustomFields('sense', customView.senseFields, customFields)],
    exampleFields: [...resolveViewFields(customView.exampleFields, baseView.exampleFields), ...resolveCustomFields('example', customView.exampleFields, customFields)],
  };
}

/** Those the view was saved with, in its order, then the others as hidden */
function resolveCustomFields(entity: EntityType, apiFields: IViewField[] = [], customFields: CustomField[]): TypedViewField<CustomFieldId>[] {
  const known = new Map(customFields.filter(f => f.entity === entity).map(f => [f.fieldId, f]));
  const saved = new Set(apiFields.map(f => f.fieldId).filter(isCustomFieldId).filter(id => known.has(id)));
  return [
    ...[...saved].map(fieldId => ({fieldId, show: !!known.get(fieldId)?.valuesAreSynced})),
    ...[...known.keys()].filter(id => !saved.has(id)).map(fieldId => ({fieldId, show: false})),
  ];
}

/** Applies API visibility and ordering to the default fields, backfilling any missing fields as hidden. */
function resolveViewFields<T extends FieldId>(apiFields: IViewField[] | undefined, defaults: TypedViewField<T>[]): TypedViewField<T>[] {
  if (!apiFields) return defaults.map((f) => ({...f}));
  return defaults.map((f) => ({...f, show: !!apiFields.find(_f => _f.fieldId === f.fieldId)}));
}

export function toApiViewFields(fields: TypedViewField<FieldId>[]): IViewField[] {
  return fields.filter(f => f.show).map(f => ({fieldId: f.fieldId}));
}
