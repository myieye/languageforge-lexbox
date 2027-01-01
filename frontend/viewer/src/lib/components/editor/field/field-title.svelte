<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {ViewBase} from '$lib/dotnet-types';
  import FieldHelpIcon from '../../../entry-editor/FieldHelpIcon.svelte';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pickViewText, type ViewText} from '$lib/views/view-text';
  import {useFieldTitle} from './field-root.svelte';

  const stateProps = useFieldTitle();

  const {
    name,
    helpId,
    description,
  }: {
    name: ViewText;
    helpId?: string | undefined;
    /** Shown as the tooltip of a name that is the same in every view */
    description?: string;
  } = $props();

  const viewService = useViewService();
  const label = $derived(pickViewText(name, viewService.currentView));
  $effect(() => {
    stateProps.label = label;
  });
  const title = $derived(
    typeof name === 'string'
      ? description
      : viewService.currentView.base === ViewBase.FieldWorks
        ? $t`${name.lite} (FieldWorks Lite)`
        : $t`${name.classic} (FieldWorks)`,
  );
</script>

<span class="col-span-full me-2 mb-2 @3xl/editor:col-span-1 max-w-max" {title}>
  <span id={stateProps.labelId} dir="auto">{label}</span><span class="whitespace-nowrap"
    >&#8288;<!-- non-breaking space that glues the last word of the label to the help icon -->
    {#if helpId}
      <FieldHelpIcon {helpId} />
    {/if}
  </span>
</span>
