import type {ICustomFieldDefinition} from '$lib/dotnet-types';
import {type EventBus, useEventBus} from '$lib/services/event-bus';
import {customFieldId, onlyInFieldWorks, toCustomFields, type CustomField} from '$lib/views/custom-fields';
import type {EntityType} from '$lib/views/entity-config';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';
import type {DetachedResourceReturn} from '$project/detached-resource';

const symbol = Symbol.for('fw-lite-custom-field-service');

export function useCustomFieldService(): CustomFieldService {
  const projectContext = useProjectContext();
  return projectContext.getOrAdd(symbol, () => new CustomFieldService(projectContext, useEventBus()));
}

/** The project's custom fields. Only a sync changes them, because FieldWorks owns them. */
export class CustomFieldService {
  readonly definitions: DetachedResourceReturn<ICustomFieldDefinition[]>;
  #latestIds: string[] = [];

  constructor(projectContext: ProjectContext, eventBus: EventBus) {
    this.definitions = projectContext.apiResource([], async (api) => {
      const definitions = await api.getCustomFieldDefinitions();
      this.#latestIds = definitions.map(({id}) => customFieldId(id));
      return definitions;
    });
    $effect(() => eventBus.onCustomFieldsChanged(projectContext.projectCode, () => void this.definitions.refetch()));
  }

  /** The text fields, by label */
  current: CustomField[] = $derived.by(() => toCustomFields(this.definitions.current));

  /** Those a search and a filter can use: what the others hold is only known in FieldWorks */
  searchable: CustomField[] = $derived(this.current.filter((field) => field.valuesAreSynced));

  /** Whether they have arrived, or loading them failed */
  settled: boolean = $derived.by(() => {
    void this.definitions.current; // starts loading them
    return this.definitions.loaded || !!this.definitions.error;
  });

  find(fieldId: string): CustomField | undefined {
    return this.current.find((field) => field.fieldId === fieldId);
  }

  /** Not reactive: while a component is torn down, reactive values are still those from before the change that removed it. */
  exists(fieldId: string): boolean {
    return this.#latestIds.includes(fieldId);
  }

  onlyInFieldWorks(entity: EntityType): string[] {
    return onlyInFieldWorks(this.definitions.current, entity);
  }
}
