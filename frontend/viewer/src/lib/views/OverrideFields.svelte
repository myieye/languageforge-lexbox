<script lang="ts">
  import {initViewService, useViewService} from '$lib/views/view-service.svelte';
  import {withReadOnlyOf, type TypedViewField, type Overrides} from './view-data';
  import type {Snippet} from 'svelte';
  import type {FieldId} from './entity-config';
  import {isCustomFieldId} from './custom-fields';

  interface Props {
    shownFields?: FieldId[];
    respectOrder?: boolean;
    /** Fields that are read-only in the current view stay so. Off by default, because a new object can fill every field */
    keepReadOnly?: boolean;
    overrides?: Overrides
    children?: Snippet;
  }

  let {
    shownFields = [],
    respectOrder = false,
    keepReadOnly = false,
    children,
    overrides = {}
  }: Props = $props();

  const viewService = useViewService();
  const overrideService = initViewService({persist: false});

  $effect.pre(() => {
    const rootView = viewService.rootView;
    const currentView = viewService.currentView;
    overrideService.overrideView({
      ...currentView, // use current view's WS's by default
      entryFields: overrideEntityFields(rootView.entryFields, currentView.entryFields),
      senseFields: overrideEntityFields(rootView.senseFields, currentView.senseFields),
      exampleFields: overrideEntityFields(rootView.exampleFields, currentView.exampleFields),
      ...overrides,
    });
  });

  function overrideEntityFields<T extends FieldId>(rootFields: TypedViewField<T>[], currentFields: TypedViewField<T>[]): TypedViewField<T>[] {
    // Only custom fields have an order of their own in a view
    const entityFields = [...rootFields.filter(f => !isCustomFieldId(f.fieldId)), ...currentFields.filter(f => isCustomFieldId(f.fieldId))];
    const filteredFields = entityFields.filter(f => shownFields.includes(f.fieldId)).map(({fieldId}) => ({fieldId, show: true}));
    if (respectOrder) {
      filteredFields.sort((a, b) => shownFields.indexOf(a.fieldId) - shownFields.indexOf(b.fieldId));
    }
    return keepReadOnly ? withReadOnlyOf(filteredFields, currentFields) : filteredFields;
  }
</script>

{@render children?.()}
