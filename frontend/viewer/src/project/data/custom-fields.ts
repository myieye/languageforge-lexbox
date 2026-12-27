import type {ICustomFieldDefinition} from '$lib/dotnet-types';
import {useProjectContext} from '$project/project-context.svelte';

const customFieldsSymbol = Symbol.for('fw-lite-custom-fields');
export function useCustomFieldDefinitions() {
  const projectContext = useProjectContext();
  return projectContext.getOrAddAsync<ICustomFieldDefinition[]>(customFieldsSymbol, [], api => api.getCustomFieldDefinitions());
}

/** It has room for one text, whatever its language. The other types have one for each writing system. */
export function isSingleText(field: Pick<ICustomFieldDefinition, 'type'>): boolean {
  return field.type === 'String';
}

/** The types whose values FieldWorks Lite can show, if they are synced. As in CustomFieldDefinition.IsText */
export function isTextField(field: Pick<ICustomFieldDefinition, 'type'>): boolean {
  return ['String', 'MultiUnicode', 'MultiString'].includes(field.type);
}
