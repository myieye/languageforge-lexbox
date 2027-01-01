import {hasCustomText, isCustomFieldId, type WithCustomFields} from '$lib/views/custom-fields';
import type {FieldId} from '$lib/views/entity-config';
import type {TypedViewField} from '$lib/views/view-data';
import {SvelteSet} from 'svelte/reactivity';

/**
 * A view's fields for one entry, sense or example. A custom field that is only shown with text stays once it was
 * shown, or clearing it would remove it under the user's cursor.
 */
export class ShownFields<T extends FieldId> {
  #object: () => WithCustomFields & {id: string};
  #fields: () => TypedViewField<T>[];
  // By object and field, because the object can be replaced by another one
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- only written and read while `current` is calculated
  #hadText = new Set<string>();
  #added = new SvelteSet<string>();

  constructor(object: () => WithCustomFields & {id: string}, fields: () => TypedViewField<T>[]) {
    this.#object = object;
    this.#fields = fields;
  }

  current: TypedViewField<T>[] = $derived.by(() => {
    const object = this.#object();
    return this.#fields().map((field) => {
      if (!field.show || !isCustomFieldId(field.fieldId)) return field;
      // Unknown values must not look like empty ones
      if (!object.customFields) return {...field, show: false};
      const key = this.#key(field.fieldId);
      if (!field.onlyWithText || this.#added.has(key) || this.#hadText.has(key)) return field;
      const show = hasCustomText(object, field.fieldId);
      if (show) this.#hadText.add(key);
      return {...field, show};
    });
  });

  /** The custom fields that aren't shown because they are empty */
  empty: T[] = $derived.by(() => {
    if (!this.#object().customFields) return [];
    const shown = this.current.filter((field) => field.show).map((field) => field.fieldId);
    return this.#fields().filter((field) => field.show && !shown.includes(field.fieldId)).map((field) => field.fieldId);
  });

  /** Shows an empty field until another object is shown */
  add(fieldId: T): void {
    this.#added.add(this.#key(fieldId));
  }

  #key(fieldId: string): string {
    return `${this.#object().id} ${fieldId}`;
  }
}
