<script lang="ts">
  import ResponsiveDialog from '$lib/components/responsive-dialog/responsive-dialog.svelte';
  import SubmitOrCancel from '$lib/components/SubmitOrCancel.svelte';
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import {ComposableInput, Input} from '$lib/components/ui/input';
  import {Label} from '$lib/components/ui/label';
  import type {IMultiString, IPartOfSpeech} from '$lib/dotnet-types';
  import {AppNotification} from '$lib/notifications/notifications';
  import {usePartsOfSpeech, useWritingSystemService, type LabeledPartOfSpeech} from '$project/data';
  import {watch} from 'runed';
  import {t} from 'svelte-i18n-lingui';

  interface Props {
    open: boolean;
    /** What the user had typed in the picker */
    typed: string;
    onpick: (pos: IPartOfSpeech) => void;
  }

  let {open = $bindable(), typed, onpick}: Props = $props();

  const partsOfSpeech = usePartsOfSpeech();
  const writingSystemService = useWritingSystemService();
  const id = $props.id();

  let search = $state('');
  let renaming = $state<LabeledPartOfSpeech>();
  let newName = $state<IMultiString>({});
  let saving = $state(false);

  watch(
    () => open,
    () => {
      if (!open) return;
      search = typed;
      renaming = undefined;
      // Someone else may have added what this user came to add
      void partsOfSpeech.refetch();
    },
  );

  function matches(options: LabeledPartOfSpeech[]) {
    return options
      .map((pos) => ({pos, match: partsOfSpeech.matchingName(pos, search)}))
      .filter(({match}) => match !== undefined);
  }
  const inProject = $derived(matches(partsOfSpeech.current));
  const standard = $derived(matches(partsOfSpeech.missingStandard));
  const typedName = $derived(search.trim());
  const canAddTyped = $derived(!!typedName && !partsOfSpeech.isTaken(typedName));

  /** Ignores a second tap: it would add a typed name twice */
  async function once(action: () => Promise<void>) {
    if (saving) return;
    saving = true;
    try {
      await action();
    } finally {
      saving = false;
    }
  }

  function pick(pos: IPartOfSpeech) {
    open = false;
    onpick(pos);
  }

  function addAndPick(add: () => Promise<IPartOfSpeech>) {
    return once(async () => {
      const added = await add();
      // Once closed, the picker may already belong to the next meaning of a task
      if (open) pick(added);
    });
  }

  const writingSystems = $derived(writingSystemService.analysisNoAudio);
  /** The changed names that another item has. Names that were double before don't block a rename. */
  const doubles = $derived(
    writingSystems.filter(({wsId}) => {
      const name = newName[wsId]?.trim();
      return !!name && name !== renaming?.name[wsId] && !!partsOfSpeech.findByName(name, renaming?.id);
    }),
  );
  const canRename = $derived(!doubles.length && writingSystems.some(({wsId}) => newName[wsId]?.trim()));

  function startRename(pos: LabeledPartOfSpeech) {
    newName = {...pos.name};
    renaming = pos;
  }

  function rename() {
    return once(async () => {
      if (!renaming || !canRename) return;
      const {label, ...pos} = renaming;
      // Other writing systems, which this form doesn't show, keep their name
      const name = {...pos.name};
      for (const {wsId} of writingSystems) {
        const value = newName[wsId]?.trim();
        if (value) name[wsId] = value;
        else delete name[wsId];
      }
      const notSaved = (await partsOfSpeech.rename(pos, name)).join('\n');
      if (notSaved) AppNotification.error($t`Some of your last changes to "${label}" were not saved`, notSaved, notSaved);
      search = '';
      renaming = undefined;
    });
  }
</script>

{#snippet optionName(pos: LabeledPartOfSpeech, match: string | undefined)}
  <span class="min-w-0 grow truncate text-start">
    {pos.label || $t`Untitled`}
    {#if match && match !== pos.label}
      <span class="text-muted-foreground font-normal">({match})</span>
    {/if}
  </span>
{/snippet}

<ResponsiveDialog
  bind:open
  title={renaming ? $t`Rename part of speech` : $t`Parts of speech`}
  contentProps={{class: 'max-w-lg content-start sm:min-h-[min(calc(100%-16px),30rem)]'}}
>
  {#if renaming}
    <form
      class="space-y-4"
      onsubmit={(e) => {
        e.preventDefault();
        void rename();
      }}
    >
      <p class="text-muted-foreground text-sm">{$t`The new name replaces the old one everywhere in this project.`}</p>
      {#each writingSystems as ws, i (ws.wsId)}
        {@const inputId = `${id}-${ws.wsId}`}
        {@const double = doubles.includes(ws)}
        <div class="space-y-1.5" title={`${ws.name} (${ws.wsId})`}>
          <Label for={inputId}>{ws.abbreviation}</Label>
          <Input
            id={inputId}
            bind:value={newName[ws.wsId]}
            autofocus={i === 0}
            aria-invalid={double || undefined}
            aria-describedby={double ? `${inputId}-double` : undefined}
          />
          {#if double}
            <p id={`${inputId}-double`} class="text-destructive text-sm">
              {$t`This name is already in the list.`}
            </p>
          {/if}
        </div>
      {/each}
      <SubmitOrCancel
        canSubmit={canRename && !saving}
        submitLabel={$t`Save`}
        onSubmit={() => void rename()}
        onCancel={() => (renaming = undefined)}
      />
    </form>
  {:else}
    <div class="space-y-4">
      <p class="text-muted-foreground text-sm">{$t`Shared with everyone in this project.`}</p>
      <ComposableInput
        bind:value={search}
        placeholder={$t`Find or type a new name`}
        inputProps={{'aria-label': $t`Find or type a new name`}}
        autofocus
        class="px-1"
      >
        {#snippet before()}
          <Icon icon="i-mdi-magnify" />
        {/snippet}
      </ComposableInput>

      {#if inProject.length}
        <section aria-labelledby="{id}-project">
          <h3 id="{id}-project" class="text-muted-foreground mb-1 text-sm font-medium">{$t`In this project`}</h3>
          <ul>
            {#each inProject as {pos, match} (pos.id)}
              <li class="flex items-center gap-1">
                <Button variant="ghost" class="min-w-0 grow justify-start px-2" onclick={() => pick(pos)}>
                  {@render optionName(pos, match)}
                </Button>
                <Button
                  variant="ghost"
                  size="icon"
                  icon="i-mdi-pencil"
                  title={$t`Rename ${pos.label}`}
                  aria-label={$t`Rename ${pos.label}`}
                  onclick={() => startRename(pos)}
                />
              </li>
            {/each}
          </ul>
        </section>
      {/if}

      {#if standard.length}
        <section aria-labelledby="{id}-standard">
          <h3 id="{id}-standard" class="text-muted-foreground mb-1 text-sm font-medium">{$t`Standard list`}</h3>
          <ul>
            {#each standard as {pos, match} (pos.id)}
              {@const {label: _, ...toAdd} = pos}
              <li>
                <Button
                  variant="ghost"
                  class="w-full justify-start px-2"
                  aria-label={$t`Add ${pos.label}`}
                  onclick={() => void addAndPick(() => partsOfSpeech.add(toAdd))}
                >
                  <Icon icon="i-mdi-plus" class="text-muted-foreground" />
                  {@render optionName(pos, match)}
                </Button>
              </li>
            {/each}
          </ul>
        </section>
      {/if}

      {#if canAddTyped}
        <Button
          variant="outline"
          icon="i-mdi-plus"
          class="h-auto min-h-10 w-full whitespace-normal"
          onclick={() => void addAndPick(() => partsOfSpeech.addNamed(typedName))}
        >
          {$t`Add "${typedName}"`}
        </Button>
      {/if}
    </div>
  {/if}
</ResponsiveDialog>
