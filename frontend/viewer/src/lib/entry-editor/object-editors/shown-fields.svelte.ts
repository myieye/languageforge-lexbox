import {hasCustomText, isCustomFieldId, type WithCustomFields} from '$lib/views/custom-fields';
import type {FieldId} from '$lib/views/entity-config';
import type {TypedViewField} from '$lib/views/view-data';

/**
 * A view's fields for one entry, sense or example. A custom field that is only shown with text stays
 * until another object is shown, or clearing it would remove it under the user's cursor.
 */
export class ShownFields<T extends FieldId> {
  #object: () => WithCustomFields & {id: string};
  #fields: () => TypedViewField<T>[];
  #objectId?: string;
  #hadText = new Set<T>();

  constructor(object: () => WithCustomFields & {id: string}, fields: () => TypedViewField<T>[]) {
    this.#object = object;
    this.#fields = fields;
  }

  current: TypedViewField<T>[] = $derived.by(() => {
    const object = this.#object();
    if (object.id !== this.#objectId) {
      this.#objectId = object.id;
      this.#hadText.clear();
    }
    return this.#fields().map((field) => {
      if (!field.show || !isCustomFieldId(field.fieldId)) return field;
      // Unknown values must not look like empty ones
      if (!object.customFields) return {...field, show: false};
      if (hasCustomText(object, field.fieldId)) this.#hadText.add(field.fieldId);
      return {...field, show: !field.onlyWithText || this.#hadText.has(field.fieldId)};
    });
  });
}
