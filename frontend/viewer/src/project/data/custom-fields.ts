import {useProjectContext} from '$project/project-context.svelte';
import {toCustomFields, type CustomField} from '$lib/views/custom-fields';
import type {EntityType} from '$lib/views/entity-config';
import {showsCustomField} from '$lib/views/view-data';
import {useViewService} from '$lib/views/view-service.svelte';

const symbol = Symbol.for('fw-lite-custom-fields');

export function useCustomFields(): (entity: EntityType) => CustomField[] {
  const definitions = useProjectContext().getOrAddAsync(symbol, [], (api) => api.getCustomFieldDefinitions());
  return (entity) => toCustomFields(definitions.current, entity);
}

/** Those the current view shows */
export function useViewCustomFields(): (entity: EntityType) => CustomField[] {
  const viewService = useViewService();
  const customFields = useCustomFields();
  return (entity) => customFields(entity).filter(({fieldId}) => showsCustomField(viewService.currentView, fieldId));
}
