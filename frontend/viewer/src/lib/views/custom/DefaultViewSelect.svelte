<script lang="ts">
  import * as Select from '$lib/components/ui/select';
  import {Label} from '$lib/components/ui/label';
  import {Button} from '$lib/components/ui/button';
  import {t} from 'svelte-i18n-lingui';
  import {ViewBase} from '$lib/dotnet-types';
  import {useCustomViewService} from '$project/data/custom-view-service.svelte';
  import {useViewService} from '../view-service.svelte';
  import {FW_LITE_VIEW, isCustomView} from '../view-data';

  const customViewService = useCustomViewService();
  const viewService = useViewService();
  const id = $props.id();

  const defaultId = $derived(customViewService.defaultViewId);
  const text = $derived.by(() => {
    if (viewService.defaultView) return viewService.defaultView.name;
    if (defaultId === undefined) return $t`Loading...`;
    return defaultId === null ? $t`Not set` : $t`View not available`;
  });

  // Without a default people see Lite, but Lite isn't selected: then nobody could choose it
  const seenView = $derived(viewService.defaultView ?? FW_LITE_VIEW);

  let saving = $state(false);
  let savedId = $state<string>();

  async function setDefault(viewId: string) {
    if (!viewId || viewId === defaultId || saving) return;
    saving = true;
    savedId = undefined;
    try {
      await customViewService.setDefaultView(viewId);
      savedId = viewId;
    } finally {
      saving = false;
    }
  }
</script>

<div class="space-y-1.5">
  <Label for="{id}-select">{$t`Default view`}</Label>
  {#if defaultId === undefined && customViewService.defaultViewFailed}
    <div class="flex flex-wrap items-center justify-between gap-2 text-sm" role="alert">
      <p>{$t`Couldn't load the default view.`}</p>
      <Button variant="outline" size="sm" icon="i-mdi-refresh" onclick={() => customViewService.refresh()}>{$t`Try again`}</Button>
    </div>
  {:else}
    <Select.Root type="single" disabled={defaultId === undefined}
                 bind:value={() => viewService.defaultView?.id ?? '', (viewId) => void setDefault(viewId)}>
      <Select.Trigger id="{id}-select" aria-describedby="{id}-help">{text}</Select.Trigger>
      <Select.Content>
        {#each viewService.views as view (view.id)}
          <Select.Item value={view.id} label={view.name}>
            <span class="min-w-0 wrap-anywhere">
              {view.name}
              {#if isCustomView(view)}
                <span class="text-muted-foreground">({view.base === ViewBase.FieldWorks ? 'Classic' : 'Lite'})</span>
              {/if}
            </span>
          </Select.Item>
        {/each}
      </Select.Content>
    </Select.Root>
  {/if}
  <p id="{id}-help" class="text-sm text-muted-foreground">{#if defaultId !== undefined}{$t`People see ${seenView.name} until they choose another view on their device.`}{/if}</p>
  <p class="text-sm font-medium" role="status">
    <!-- Not once that view is deleted -->
    {#if savedId && savedId === viewService.defaultView?.id}{$t`Default view changed. Others get it when they open the project after their next sync.`}{/if}
  </p>
</div>
