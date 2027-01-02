<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import * as Dialog from '$lib/components/ui/dialog';
  import {formatNumber} from '$lib/components/ui/format';
  import {Label} from '$lib/components/ui/label';
  import * as Select from '$lib/components/ui/select';
  import {Textarea} from '$lib/components/ui/textarea';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import {useWritingSystemService} from '$project/data';
  import {plural, t} from 'svelte-i18n-lingui';
  import {MAX_PROMPTS, readColumns, readTextFile} from './word-list-file';
  import type {WordList} from './word-list.svelte';

  let {list, open = $bindable(), onClosed}: {list: WordList; open: boolean; onClosed: () => void} = $props();
  const writingSystems = useWritingSystemService();
  const languages = $derived(writingSystems.analysisNoAudio);

  let text = $state('');
  let isCsv = $state(false);
  let unreadable = $state(false);
  let starting = $state(false);
  const close = () => starting || (open = false);
  let fileInput = $state<HTMLInputElement>();

  const columns = $derived(readColumns(text, isCsv, languages));
  let chosenColumn = $state<number>();
  const columnIndex = $derived(chosenColumn !== undefined && chosenColumn < columns.length ? chosenColumn : Math.max(0, columns.findIndex(({language}) => language)));
  const column = $derived(columns[columnIndex]);
  let chosenLanguage = $state<string>();
  const languageId = $derived(chosenLanguage ?? column?.language ?? languages[0]?.wsId);
  const language = $derived(languages.find(({wsId}) => wsId === languageId));
  const count = $derived(column?.prompts.length ?? 0);
  function sample(index: number): string {
    return columns[index].prompts.slice(0, 3).join(' · ');
  }

  async function readFile(file: File) {
    const content = await readTextFile(file);
    unreadable = content === undefined;
    if (content === undefined) return;
    isCsv = /\.csv$/i.test(file.name);
    chosenColumn = chosenLanguage = undefined;
    text = content;
  }

  async function start() {
    if (!column || !language) return;
    starting = true;
    try {
      await list.replace({prompts: column.prompts, language: language.wsId});
      open = false;
    } finally {
      starting = false;
    }
  }

  useBackHandler({addToStack: () => open, onBack: close, key: 'word-list'});
</script>

<Dialog.Root bind:open={() => open, (value) => value ? (open = true) : close()}>
  <Dialog.DialogContent class="sm:max-w-xl" onCloseAutoFocus={(event) => {
    if (!list.open) return;
    event.preventDefault(); // the button that opened it may be gone
    onClosed();
  }}>
    <Dialog.DialogHeader>
      <Dialog.DialogTitle>{list.open ? $t`Another list of meanings` : $t`List of meanings`}</Dialog.DialogTitle>
      <Dialog.DialogDescription>{$t`FieldWorks Lite shows the meanings one by one, and you add your words for them.`}</Dialog.DialogDescription>
    </Dialog.DialogHeader>
    <div class="flex min-w-0 flex-col gap-4">
      <div class="flex flex-col gap-1">
        <Label for="word-list-text">{$t`One meaning per line`}</Label>
        <Textarea id="word-list-text" bind:value={text} dir="auto" class="field-sizing-fixed h-40" oninput={() => (unreadable = false)} />
      </div>
      <Button variant="outline" icon="i-mdi-file-document-outline" onclick={() => fileInput?.click()}>{$t`Select file`}</Button>
      {#if unreadable}
        <p class="text-destructive text-sm" role="alert">{$t`This file can't be read. Save it as a text or CSV file, or copy the meanings and paste them here.`}</p>
      {/if}
      {#if columns.length > 1}
        <div class="flex flex-col gap-1">
          <Label for="word-list-column">{$t`Column`}</Label>
          <Select.Root type="single" value={String(columnIndex)} onValueChange={(value) => { chosenColumn = Number(value); chosenLanguage = undefined; }}>
            <Select.Trigger id="word-list-column" class="w-full"><span class="truncate">{sample(columnIndex)}</span></Select.Trigger>
            <Select.Content>
              {#each columns as _, i (i)}<Select.Item value={String(i)} label={sample(i)} />{/each}
            </Select.Content>
          </Select.Root>
        </div>
      {/if}
      {#if column && language}
        <div class="flex flex-col gap-1">
          <Label for="word-list-language">{$t`Language of the list`}</Label>
          {#if languages.length > 1}
            <Select.Root type="single" value={language.wsId} onValueChange={(value) => (chosenLanguage = value)}>
              <Select.Trigger id="word-list-language" class="w-full">{language.name}</Select.Trigger>
              <Select.Content>
                {#each languages as {wsId, name} (wsId)}<Select.Item value={wsId} label={name} />{/each}
              </Select.Content>
            </Select.Root>
          {:else}
            <span id="word-list-language">{language.name}</span>
          {/if}
        </div>
      {/if}
      {#if count > MAX_PROMPTS}
        <p class="text-destructive text-sm" role="alert">{$t`This list is too long. It can have at most ${formatNumber(MAX_PROMPTS)} meanings.`}</p>
      {/if}
    </div>
    <Dialog.DialogFooter>
      <Button class="h-auto min-h-10 whitespace-normal" disabled={!count || count > MAX_PROMPTS} loading={starting} onclick={start}>
        {count ? $plural(count, {one: 'Start with # meaning', other: 'Start with # meanings'}) : $t`Start`}
      </Button>
    </Dialog.DialogFooter>
    <input bind:this={fileInput} type="file" accept=".txt,.csv,.tsv,.tab,text/*" class="hidden" data-testid="word-list-file"
      onchange={({currentTarget}) => { const file = currentTarget.files?.[0]; currentTarget.value = ''; if (file) void readFile(file); }} />
  </Dialog.DialogContent>
</Dialog.Root>
