import type {ICustomFieldDefinition} from '$lib/dotnet-types';
import {useCustomFieldService} from './custom-field-service.svelte';

export function useCustomFieldDefinitions() {
  return useCustomFieldService().definitions;
}

/** It has room for one text, whatever its language. The other types have one for each writing system. */
export function isSingleText(field: Pick<ICustomFieldDefinition, 'type'>): boolean {
  return field.type === 'String';
}

/** The types whose values FieldWorks Lite can show, if they are synced. As in CustomFieldDefinition.IsText */
export function isTextField(field: Pick<ICustomFieldDefinition, 'type'>): boolean {
  return ['String', 'MultiUnicode', 'MultiString'].includes(field.type);
}
