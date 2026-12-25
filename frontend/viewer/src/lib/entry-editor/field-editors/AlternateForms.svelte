<script lang="ts">
  import {AllomorphKind, type IAllomorph, type IEntry} from '$lib/dotnet-types';
  import {tryUseFieldBody} from '$lib/components/editor/field/field-root.svelte';
  import {useWritingSystemService} from '$project/data';
  import {morphTypeLabel, useMorphTypesService} from '$project/data/morph-types.svelte';
  import {t} from 'svelte-i18n-lingui';
  import type {ReadonlyDeep} from 'type-fest';

  const {allomorphs, entry}: {allomorphs: IAllomorph[]; entry: ReadonlyDeep<IEntry>} = $props();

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
</script>

<div>
  <ul aria-labelledby={labelledBy} class="rounded-md border divide-y">
    {#each allomorphs as allomorph (allomorph.id)}
      {@const isProcess = allomorph.kind === AllomorphKind.AffixProcess}
      {@const morphType = otherMorphType(allomorph)}
      <li class="flex flex-wrap items-baseline gap-x-4 px-3 py-2">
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
</div>
