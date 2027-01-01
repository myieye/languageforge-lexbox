<script lang="ts">
  import {initViewService, useViewService} from '$lib/views/view-service.svelte';
  import type {TypedViewField, Overrides} from './view-data';
  import type {Snippet} from 'svelte';
  import type {FieldId} from './entity-config';
  import {isCustomFieldId} from './custom-fields';

  interface Props {
    shownFields?: FieldId[];
    respectOrder?: boolean;
    overrides?: Overrides
    children?: Snippet;
  }

  let {
    shownFields = [],
    respectOrder = false,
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
      entryFields: overrideEntityFields(rootView.entryFields, currentView.entryFields, shownFields, respectOrder),
      senseFields: overrideEntityFields(rootView.senseFields, currentView.senseFields, shownFields, respectOrder),
      exampleFields: overrideEntityFields(rootView.exampleFields, currentView.exampleFields, shownFields, respectOrder),
      ...overrides,
    });
  });

  function overrideEntityFields<T extends FieldId>(rootFields: TypedViewField<T>[], currentFields: TypedViewField<T>[], shownFields: FieldId[], respectOrder: boolean): TypedViewField<T>[] {
    // Only custom fields have an order of their own in a view
    const entityFields = [...rootFields.filter(f => !isCustomFieldId(f.fieldId)), ...currentFields.filter(f => isCustomFieldId(f.fieldId))];
    const filteredFields = entityFields.filter(f => shownFields.includes(f.fieldId)).map(({fieldId}) => ({fieldId, show: true}));
    if (respectOrder) {
      filteredFields.sort((a, b) => shownFields.indexOf(a.fieldId) - shownFields.indexOf(b.fieldId));
    }
    return filteredFields;
  }
</script>

{@render children?.()}
