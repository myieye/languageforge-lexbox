<script lang="ts">
  import {AllomorphKind, NewAllomorphProblem, type IAllomorph, type IEntry} from '$lib/dotnet-types';
  import {tryUseFieldBody} from '$lib/components/editor/field/field-root.svelte';
  import {useWritingSystemService} from '$project/data';
  import {morphTypeLabel, useMorphTypesService} from '$project/data/morph-types.svelte';
  import {Button} from '$lib/components/ui/button';
  import type {AlternateForms} from '../allomorphs.svelte';
  import AddAllomorphDialog from './AddAllomorphDialog.svelte';
  import {onDestroy} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import type {ReadonlyDeep} from 'type-fest';

  const {alternateForms, entry, readonly}: {alternateForms: AlternateForms; entry: ReadonlyDeep<IEntry>; readonly: boolean} = $props();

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

  const newType = $derived(readonly ? undefined : alternateForms.newType);
  let adding = $state(false);
  let addedId = $state<string>();
  let addedTimeout: ReturnType<typeof setTimeout>;
  onDestroy(() => clearTimeout(addedTimeout));

  function onadded(id: string) {
    void alternateForms.refresh();
    addedId = id;
    clearTimeout(addedTimeout);
    addedTimeout = setTimeout(() => addedId = undefined, 3000);
  }

  function scrollIntoView(line: HTMLElement) {
    line.scrollIntoView({block: 'nearest', behavior: 'smooth'});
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
        {@const added = allomorph.id === addedId}
        <li {@attach added && scrollIntoView} data-added={added || undefined} class="data-added:bg-primary/15 transition-colors flex flex-wrap items-baseline gap-x-4 px-3 py-2">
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
  {#if newType?.morphType}
    <div class="text-right">
      <Button icon="i-mdi-plus" size="xs" onclick={() => adding = true}>{$t`Add allomorph`}</Button>
    </div>
    <AddAllomorphDialog bind:open={adding} {entry} morphType={newType.morphType} alternateForms={alternateForms.current} {onadded} />
  {:else if newType}
    <p class="mt-1 text-sm text-muted-foreground">
      {#if newType.problem === NewAllomorphProblem.LexemeFormHasConditions}
        {$t`The lexeme form is only used in certain environments, so allomorphs have to be added in FieldWorks Classic.`}
      {:else if newType.problem === NewAllomorphProblem.NoLexemeForm}
        {$t`Fill in the lexeme form to add allomorphs.`}
      {:else}
        {$t`Allomorphs of this morph type have to be added in FieldWorks Classic.`}
      {/if}
    </p>
  {/if}
  <span class="sr-only" aria-live="polite">{addedId ? $t`Allomorph added` : ''}</span>
</div>
