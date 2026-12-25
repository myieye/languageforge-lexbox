<script lang="ts">
  import {AllomorphKind, type IAllomorph, type IEntry} from '$lib/dotnet-types';
  import {tryUseFieldBody} from '$lib/components/editor/field/field-root.svelte';
  import {useWritingSystemService} from '$project/data';
  import {morphTypeLabel, useMorphTypesService} from '$project/data/morph-types.svelte';
  import {Button} from '$lib/components/ui/button';
  import type {AlternateFormsResource} from '../allomorphs.svelte';
  import AddAllomorphDialog from './AddAllomorphDialog.svelte';
  import {onDestroy, tick} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import type {ReadonlyDeep} from 'type-fest';

  let {alternateForms, entry, canAdd, adding = $bindable()}: {
    alternateForms: AlternateFormsResource;
    entry: ReadonlyDeep<IEntry>;
    canAdd: boolean;
    /** The dialog is open */
    adding: boolean;
  } = $props();

  const labelledBy = tryUseFieldBody()?.labelId;
  const writingSystemService = useWritingSystemService();
  const morphTypes = useMorphTypesService();

  function texts({form, morphType}: IAllomorph) {
    return writingSystemService.vernacularNoAudio.flatMap(({wsId}) => {
      const text = morphTypes.decorate(form[wsId], morphType);
      return text ? {wsId, text, color: writingSystemService.wsColor(wsId, 'vernacular')} : [];
    });
  }

  function otherMorphType({morphType}: IAllomorph): string | undefined {
    const other = morphType !== entry.morphType && morphTypes.byKind(morphType);
    return other ? morphTypeLabel(other, writingSystemService) : undefined;
  }

  let addedId = $state<string>();
  let addedTimeout: ReturnType<typeof setTimeout>;
  onDestroy(() => clearTimeout(addedTimeout));
  let list = $state<HTMLElement>();

  async function onadded(id: string) {
    await alternateForms.refresh();
    addedId = id;
    clearTimeout(addedTimeout);
    addedTimeout = setTimeout(() => addedId = undefined, 3000);
    await tick();
    list?.querySelector('[data-added]')?.scrollIntoView({block: 'nearest', behavior: 'smooth'});
  }
</script>

<div>
  {#if alternateForms.current.length}
  <ul bind:this={list} aria-labelledby={labelledBy} class="rounded-md border divide-y">
    {#each alternateForms.current as allomorph (allomorph.id)}
      {@const isProcess = allomorph.kind === AllomorphKind.AffixProcess}
      {@const morphType = otherMorphType(allomorph)}
      <li data-added={allomorph.id === addedId || undefined} class="data-added:bg-primary/15 transition-colors flex flex-wrap items-baseline gap-x-4 px-3 py-2">
        <span class="min-w-12 break-words">
          {#each texts(allomorph) as {wsId, text, color}, i (wsId)}
            {i ? ', ' : ''}<span class={color} lang={wsId} data-ws={wsId}>{text}</span>
          {:else}
            <span class="text-muted-foreground">{isProcess ? $t`Affix process` : $t`(no form)`}</span>
          {/each}
        </span>
        {#each allomorph.environments as environment (environment.id)}
          {#if environment.text}<bdi class="text-muted-foreground">{environment.text}</bdi>{/if}
        {/each}
        {#if isProcess && texts(allomorph).length}<span class="text-muted-foreground">{$t`Affix process`}</span>{/if}
        {#if morphType}<span class="text-muted-foreground">{morphType}</span>{/if}
      </li>
    {/each}
  </ul>
  <p class="mt-1 text-sm text-muted-foreground">{$t`Can only be changed in FieldWorks Classic`}</p>
  {/if}
  {#if canAdd}
    <div class="text-right">
      <Button icon="i-mdi-plus" size="xs" onclick={() => adding = true}>{$t`Allomorph`}</Button>
    </div>
  {/if}
  <span class="sr-only" aria-live="polite">{addedId ? $t`Allomorph added` : ''}</span>
  <!-- An open dialog stays when the entry is deleted elsewhere, so that what is typed in it isn't lost -->
  {#if canAdd || adding}
    <AddAllomorphDialog bind:open={adding} {entry} alternateForms={alternateForms.current} {onadded} />
  {/if}
</div>
