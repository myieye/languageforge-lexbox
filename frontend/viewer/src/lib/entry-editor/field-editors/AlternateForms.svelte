<script lang="ts">
  import {AllomorphKind, type IAllomorph, type IEntry} from '$lib/dotnet-types';
  import {Button} from '$lib/components/ui/button';
  import {tryUseFieldBody} from '$lib/components/editor/field/field-root.svelte';
  import {useWritingSystemService} from '$project/data';
  import {morphTypeLabel, useMorphTypesService} from '$project/data/morph-types.svelte';
  import type {AlternateForms} from '../allomorphs.svelte';
  import {t} from 'svelte-i18n-lingui';
  import type {ReadonlyDeep} from 'type-fest';

  const {alternateForms, entry}: {alternateForms: AlternateForms; entry: ReadonlyDeep<IEntry>} = $props();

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
  {#if alternateForms.failed}
    <p class="flex flex-wrap items-center gap-2 text-sm text-muted-foreground" role="status">
      {$t`Couldn't load the allomorphs.`}
      <Button variant="outline" size="xs" icon="i-mdi-refresh" onclick={() => alternateForms.refresh()}>{$t`Try again`}</Button>
    </p>
  {/if}
  {#if alternateForms.current.length}
    <ul aria-labelledby={labelledBy} class="rounded-md border divide-y">
      {#each alternateForms.current as allomorph (allomorph.id)}
        {@const isProcess = allomorph.kind === AllomorphKind.AffixProcess}
        {@const morphType = otherMorphType(allomorph)}
        {@const forms = texts(allomorph)}
        <li class="flex flex-wrap items-baseline gap-x-4 px-3 py-2">
          <span class="min-w-12 break-words">
            {#each forms as {wsId, text, color}, i (wsId)}
              {i ? ', ' : ''}<bdi class={color} lang={wsId} data-ws={wsId}>{text}</bdi>
            {:else}
              <span class="text-muted-foreground">{isProcess ? $t`Affix process` : $t`(no form)`}</span>
            {/each}
          </span>
          {#each allomorph.environments as environment (environment.id)}
            {@const name = writingSystemService.pickBestAlternative(environment.name, 'analysis')}
            {#if environment.text || name}
              <span class="text-muted-foreground">
                <bdi>{environment.text || name}</bdi>
                {#if environment.text && name && name !== environment.text}<bdi class="italic">{name}</bdi>{/if}
              </span>
            {/if}
          {/each}
          {#if isProcess && forms.length}<span class="text-muted-foreground">{$t`Affix process`}</span>{/if}
          {#if allomorph.isAbstract}<span class="text-muted-foreground">{$t`Abstract`}</span>{/if}
          {#if morphType}<span class="text-muted-foreground">{morphType}</span>{/if}
        </li>
      {/each}
    </ul>
    <p class="mt-1 text-sm text-muted-foreground">{$t`Can only be changed in FieldWorks Classic`}</p>
  {/if}
</div>
